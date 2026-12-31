using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using protectZ.api;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.api.Modules.Identity;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Identity;
using protectZ.domain.Modules.Organizations;

/// <summary>The real API on a free port, with the database of scripts/test-database.sh, a movable clock and a mailbox.</summary>
sealed class TestApi : IAsyncDisposable
{
    private readonly string _files = Directory.CreateTempSubdirectory("protectz-test").FullName;
    private readonly WebApplication _app;
    private HttpClient _http = new();

    public MovableTime Time { get; } = new();
    public Mailbox Mail { get; } = new();
    public IServiceProvider Services => _app.Services;

    /// <summary>Address the API listens on, such as http://127.0.0.1:51234.</summary>
    public string Url => _app.Urls.Single();

    /// <param name="changes">Configuration to add or replace.</param>
    /// <param name="services">Changes the services after everything is registered.</param>
    private TestApi(Dictionary<string, string?>? changes, Action<IServiceCollection>? services)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = Connection("app"),
            ["ConnectionStrings:AuthDatabase"] = Connection("auth"),
            ["ConnectionStrings:Ops"] = Connection("ops"),
            ["ConnectionStrings:RabbitMq"] = "",
            ["Messaging:PollInterval"] = "1.00:00:00", // Tests publish when they need it: see Publish.
            ["Auth:PublicUrl"] = "https://app.example.test/",
            ["Auth:CheckBreachedPasswords"] = "false",
            ["Auth:CredentialRequestsPerMinute"] = "10000",
            ["Auth:RefusedSignInTime"] = "00:00:00",
            ["Quotas:OrganizationsPerDay"] = "100000",
            ["Quotas:InvitationsPerHour"] = "100000",
            ["RateLimits:PerUserPerMinute"] = "100000",
            ["RateLimits:PerOrganizationPerMinute"] = "100000",
            ["DataProtection:KeyDirectory"] = _files,
            ["Email:From"] = "no-reply@example.test",
            ["Email:PickupDirectory"] = _files,
        });
        if (changes is not null) builder.Configuration.AddInMemoryCollection(changes);
        builder.AddProtectZ();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time));
        builder.Services.Replace(ServiceDescriptor.Singleton<IEmailSender>(Mail));
        builder.Services.PostConfigure<RateLimiterOptions>(o => o.GlobalLimiter = null); // Hundreds of requests from one address.
        services?.Invoke(builder.Services);
        _app = builder.Build();
        _app.UseApi();
        Mail.Refresh = Publish;
    }

    /// <summary>Publishes everything in the outbox now. Without a broker the consumers have run when it returns.</summary>
    public void Publish()
    {
        while (Services.GetRequiredService<IOutboxRelay>().PublishPendingAsync(default).GetAwaiter().GetResult() > 0) { }
    }

    public static async Task<TestApi> StartAsync(Dictionary<string, string?>? changes = null, Action<IServiceCollection>? services = null)
    {
        await using (var db = new ProtectZDbContext(DatabaseNaming.Options<ProtectZDbContext>(Connection("migrator")))) await db.Database.MigrateAsync();
        var api = new TestApi(changes, services);
        await api._app.StartAsync();
        api._http = new HttpClient { BaseAddress = new Uri(api._app.Urls.Single()) };
        return api;
    }

    public static string Connection(string role)
    {
        static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is not set.");
        return new NpgsqlConnectionStringBuilder
        {
            Host = Env("PROTECTZ_TEST_PGHOST"), Port = int.Parse(Env("PROTECTZ_TEST_PGPORT"), CultureInfo.InvariantCulture),
            Database = Env("PROTECTZ_TEST_PGDATABASE"), Username = $"sm_{role}", Password = Env($"SM_{role.ToUpperInvariant()}_PASSWORD"),
        }.ConnectionString;
    }

    /// <param name="idempotencyKey">
    /// Sent as Idempotency-Key. Null sends a new key with every POST, which endpoints without the header ignore; "" sends none.
    /// </param>
    public async Task<Reply> Send(
        string method, string path, Person? person, object? body = null, Guid? org = null, string? ifMatch = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v1/{path}");
        if (body is not null) request.Content = JsonContent.Create(body);
        idempotencyKey ??= method == "POST" ? Guid.NewGuid().ToString() : "";
        if (idempotencyKey.Length > 0) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        if (person is not null) request.Headers.Add("Authorization", $"Bearer {person.Token}");
        if (org is not null) request.Headers.Add("X-Organization-Id", org.ToString());
        if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return new(response.StatusCode, text.Length == 0 ? null : JsonDocument.Parse(text).RootElement, response.Headers.ETag?.Tag, response.Headers.Location)
        {
            Headers = response.Headers,
        };
    }

    /// <summary>A path outside /api/v1, such as the OpenAPI document.</summary>
    public async Task<(HttpStatusCode Status, string Text)> Get(string path)
    {
        using var response = await _http.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Users are written directly: password hashing is slow, and signing in is covered by Identity.Tests.</summary>
    public async Task<Person> NewPerson(string name, bool mfa = true)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var user = new User
        {
            Email = $"{name}@test.example", DisplayName = name, SecurityStamp = Guid.NewGuid().ToString("N"),
            Status = UserStatus.Active, EmailVerifiedAt = DateTimeOffset.UtcNow,
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return await SignIn(user.Id, user.Email, mfa);
    }

    public async Task<Person> SignIn(Guid userId, string email, bool mfa)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var session = new UserSession
        {
            UserId = userId, Device = "test", Ip = IPAddress.Loopback, ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
            MfaVerifiedAt = mfa ? DateTimeOffset.UtcNow : null,
        };
        db.Add(session);
        await db.SaveChangesAsync();
        return new(userId, email, Services.GetRequiredService<IAccessTokenIssuer>().Issue(userId, session.Id).Token);
    }

    public async Task<T> InTenant<T>(Guid org, Func<ProtectZDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().RunAsync(org, (db, _) => work(db), default);
    }

    public async Task<Guid> NewOrganization(Person owner, string kind = "organization", string name = "Acme") =>
        (await Send("POST", "organizations", owner, new { name, kind })).Id;

    /// <summary>Adds a member without an invitation.</summary>
    public Task<Guid> Join(Guid org, Person person, Role role) => InTenant(org, async db =>
    {
        var key = EnumText.ToText(role);
        var roleId = await db.Set<RoleDefinition>().Where(r => r.OrganizationId == null && r.Key == key).Select(r => r.Id).SingleAsync();
        var member = new OrganizationMember { OrganizationId = org, UserId = person.Id };
        db.AddRange(member, new MemberRole { OrganizationId = org, MemberId = member.Id, RoleId = roleId });
        await db.SaveChangesAsync();
        return member.Id;
    });

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        _http.Dispose();
        Directory.Delete(_files, true);
    }
}

sealed record Person(Guid Id, string Email, string Token);

sealed record Reply(HttpStatusCode Status, JsonElement? Body, string? ETag, Uri? Location)
{
    public System.Net.Http.Headers.HttpResponseHeaders? Headers { get; init; }
    public string? Header(string name) => Headers?.TryGetValues(name, out var values) == true ? string.Join(",", values) : null;
    public string? Code => Body?.TryGetProperty("code", out var code) == true ? code.GetString() : null;
    public Guid Id => Body!.Value.GetProperty("id").GetGuid();
    public List<JsonElement> Items => [.. Body!.Value.GetProperty("items").EnumerateArray()];
    public string Text(string name) => Body!.Value.GetProperty(name).GetString()!;
    public string Comparable => string.Join(",", Body!.Value.EnumerateObject().Where(p => p.Name is not ("correlationId" or "instance")).Select(p => p.ToString()));

    public void Is(HttpStatusCode status, string name, string? code = null) =>
        Check.That(Status == status && (code is null || Code == code), $"{name}: {(int)Status} {Body}");
}

sealed class MovableTime : TimeProvider
{
    public TimeSpan Offset { get; set; }
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
}

sealed class Mailbox : IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Text)> _sent = [];

    /// <summary>Called before reading, because emails wait in the outbox.</summary>
    public Action Refresh { get; set; } = () => { };

    /// <summary>Set it to make the mail server fail.</summary>
    public Func<Exception?> Failure { get; set; } = () => null;
    public int Attempts;
    public int Count(string to) => _sent.Count(m => m.To == to);
    public Task SendAsync(string recipient, string subject, string text, CancellationToken ct)
    {
        Interlocked.Increment(ref Attempts);
        if (Failure() is { } failure) return Task.FromException(failure);
        _sent.Enqueue((recipient, text));
        return Task.CompletedTask;
    }
    public (string To, string Text) Last(string to)
    {
        Refresh();
        return _sent.Last(m => m.To == to);
    }
    public string Token(string to) => Last(to).Text.Split("#token=")[1].Split('\n')[0].Trim();
}

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using protectZ.api.Common;
using protectZ.api.Modules.Health;
using protectZ.application.Common;
using protectZ.domain.Common.Exceptions;

var log = new RecordingLogger();

async Task<WebApplication> Start(int limit, Dictionary<string, string?>? settings = null)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
    if (settings is not null) builder.Configuration.AddInMemoryCollection(settings);
    builder.Logging.ClearProviders().AddProvider(log);
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.AddApi(builder.Configuration, builder.Environment, limit);
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddControllers()
        .AddApplicationPart(typeof(HealthController).Assembly)
        .AddApplicationPart(typeof(ProbeController).Assembly);
    var app = builder.Build();
    app.UseApi();
    await app.StartAsync();
    return app;
}

async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
string Header(HttpResponseMessage r) => r.Headers.TryGetValues("X-Correlation-Id", out var v) ? v.Single() : "";

await using (var app = await Start(100))
{
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

    var ok = await http.GetAsync("/ok");
    Check.That(Header(ok).Length == 32, "correlation id generated");
    Check.That(ok.Headers.CacheControl?.NoStore == true, "no-store set");
    string Raw(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues(name, out var v) || r.Content.Headers.TryGetValues(name, out v) ? string.Join(",", v) : "";
    foreach (var (name, value) in new[]
    {
        ("X-Content-Type-Options", "nosniff"), ("Referrer-Policy", "no-referrer"), ("Cross-Origin-Resource-Policy", "same-origin"),
        ("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'"),
    })
    {
        Check.That(Raw(ok, name) == value, $"security header {name}");
        Check.That(Raw(await http.GetAsync("/no-such-path"), name) == value, $"security header {name} also on errors");
    }

    using var good = new HttpRequestMessage(HttpMethod.Get, "/ok") { Headers = { { "X-Correlation-Id", "abc-12345678" } } };
    Check.That(Header(await http.SendAsync(good)) == "abc-12345678", "well-formed id echoed");
    using var bad = new HttpRequestMessage(HttpMethod.Get, "/ok") { Headers = { { "X-Correlation-Id", "<script>alert(1)</script>" } } };
    Check.That(Header(await http.SendAsync(bad)).Length == 32, "malformed id replaced");

    var boom = await http.GetAsync("/boom");
    var text = await boom.Content.ReadAsStringAsync();
    Check.That(boom.StatusCode == HttpStatusCode.InternalServerError, "500 status");
    Check.That(!text.Contains("secret-connection-string") && !text.Contains("InvalidOperation"), "no exception detail leaked");
    var p = await Json(boom);
    Check.That(p.GetProperty("code").GetString() == "internal_error", "500 code");
    Check.That(p.GetProperty("correlationId").GetString() == Header(boom), "body and header ids match");

    Check.That(log.Errors.Any(e => e?.Message == "secret-connection-string"), "unexpected exception is logged");
    log.Errors.Clear();

    foreach (var (path, status, code) in new[]
    {
        ("/throw/validation", 400, "validation_failed"), ("/throw/forbidden", 403, "owner_protected"),
        ("/throw/not-found", 404, "not_found"), ("/throw/conflict", 409, "last_owner"),
    })
    {
        var response = await http.GetAsync(path);
        var body = await Json(response);
        Check.That((int)response.StatusCode == status && body.GetProperty("code").GetString() == code, $"{path} status and code");
        Check.That(response.Content.Headers.ContentType?.MediaType == "application/problem+json", $"{path} media type");
        Check.That(body.GetProperty("correlationId").GetString() == Header(response), $"{path} correlation id");
        Check.That(body.TryGetProperty("errors", out var errors) == (status == 400), $"{path} errors only for validation");
        if (status == 400) Check.That(errors.GetProperty("name")[0].GetString() == "Required.", "field error returned");
    }
    Check.That(log.Errors.Count == 0, "expected failures are not logged as errors");

    using var html = new HttpRequestMessage(HttpMethod.Get, "/throw/not-found") { Headers = { { "Accept", "text/html" } } };
    Check.That((await http.SendAsync(html)).StatusCode == HttpStatusCode.NotFound, "status kept when JSON is not accepted");

    var wrongType = await http.PostAsync("/body", new StringContent("{\"count\":\"abc\"}", Encoding.UTF8, "application/json"));
    var wrongText = await wrongType.Content.ReadAsStringAsync();
    Check.That(wrongType.StatusCode == HttpStatusCode.BadRequest && wrongText.Contains("validation_failed"), "malformed body is 400");
    Check.That(!wrongText.Contains("System.") && !wrongText.Contains("ProbeBody"), "malformed body leaks no type names");

    using var extra = new StringContent("{\"count\":1,\"isAdmin\":true}", Encoding.UTF8, "application/json");
    Check.That((await http.PostAsync("/body", extra)).StatusCode == HttpStatusCode.BadRequest, "unknown field rejected");

    var missing = await http.GetAsync("/nope");
    Check.That(missing.StatusCode == HttpStatusCode.NotFound && (await Json(missing)).GetProperty("code").GetString() == "not_found", "404 problem");
    var invalid = await http.GetAsync("/number?n=abc");
    Check.That(invalid.StatusCode == HttpStatusCode.BadRequest && (await Json(invalid)).GetProperty("code").GetString() == "validation_failed", "400 problem");
}

// Client addresses from X-Forwarded-For only from a listed proxy (P1-15).
foreach (var (proxy, expected) in new[] { ((string?)null, "127.0.0.1"), ("127.0.0.1", "203.0.113.7"), ("10.1.2.3", "127.0.0.1") })
{
    await using var app = await Start(100, proxy is null ? null : new() { ["ForwardedHeaders:KnownProxies:0"] = proxy });
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    using var request = new HttpRequestMessage(HttpMethod.Get, "/client") { Headers = { { "X-Forwarded-For", "198.51.100.1, 203.0.113.7" } } };
    var seen = await (await http.SendAsync(request)).Content.ReadAsStringAsync();
    Check.That(seen.Trim('"') == expected, $"client address with trusted proxy {proxy ?? "none"}: {seen}");
}

await using (var app = await Start(2))
{
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    await http.GetAsync("/ok"); await http.GetAsync("/ok");
    for (var i = 0; i < 4; i++)
    {
        var live = await http.GetAsync("/health/live");
        Check.That(live.StatusCode == HttpStatusCode.OK && await live.Content.ReadAsStringAsync() == "Healthy", "health is not rate limited");
    }
    var limited = await http.GetAsync("/ok");
    Check.That(limited.StatusCode == HttpStatusCode.TooManyRequests, "429 after limit");
    Check.That(limited.Headers.RetryAfter is not null, "Retry-After present");
    Check.That((await Json(limited)).GetProperty("code").GetString() == "rate_limited", "429 code");
}

var cursor = new Cursor(new DateTimeOffset(2026, 12, 25, 1, 2, 3, TimeSpan.Zero), Guid.CreateVersion7());
Check.That(Cursor.TryDecode(cursor.Encode(), out var back) && back == cursor, "cursor round trip");
foreach (var junk in new[] { null, "", "!!!", "YWJj", new string('A', 500), "OTk5OTk5OTk5OTk5OTk5OTk5OXww" })
    Check.That(!Cursor.TryDecode(junk, out _), $"cursor rejects {junk?.Length}");
Check.That(PageLimit.TryResolve(null, out var d) && d == 25, "default limit");
Check.That(PageLimit.TryResolve(100, out _) && !PageLimit.TryResolve(101, out _) && !PageLimit.TryResolve(0, out _), "limit bounds");

return Check.Summary("Web conventions");

[ApiController, AllowAnonymous]
public sealed class ProbeController : ControllerBase
{
    [HttpGet("/ok")] public string Ok1() => "ok";
    [HttpGet("/client")] public string Client() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
    [HttpGet("/boom")] public string Boom() => throw new InvalidOperationException("secret-connection-string");
    [HttpGet("/number")] public int Number(int n) => n;
    [HttpPost("/body")] public int Body(ProbeBody body) => body.Count;
    [HttpGet("/throw/{kind}")]
    public string Throw(string kind) => throw (kind switch
    {
        "validation" => new ValidationException("name", "Required."),
        "forbidden" => new ForbiddenException("Owner only.", "owner_protected"),
        "not-found" => new NotFoundException("No such member."),
        _ => new ConflictException("Last owner.", "last_owner"),
    });
}

public sealed record ProbeBody(int Count);

sealed class RecordingLogger : ILoggerProvider, ILogger
{
    public System.Collections.Concurrent.ConcurrentBag<Exception?> Errors { get; } = [];
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (level >= LogLevel.Error) Errors.Add(exception);
    }
    public void Dispose() { }
}

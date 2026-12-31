using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MimeKit;
using protectZ.api.Common.Security;
using protectZ.api.Modules.Identity;

/// <summary>Real time plus an offset, so that tests can move forward.</summary>
sealed class MovableTime : TimeProvider
{
    public TimeSpan Offset { get; set; }
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
}

sealed class AllLogs : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Lines { get; } = [];
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> formatter) =>
        Lines.Enqueue($"{formatter(state, e)} {e}");
    public void Dispose() { }
}

sealed class StubHttp(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
}

sealed record Reply(HttpStatusCode Status, JsonElement? Body, string? Cookie, string? CookieHeader)
{
    public string? Code => Body?.TryGetProperty("code", out var code) == true ? code.GetString() : null;
    public string AccessToken => Body!.Value.GetProperty("accessToken").GetString()!;
}

/// <summary>Sends requests and keeps no state, so that each test chooses which token and cookie to use.</summary>
/// <param name="publish">Sends the emails that wait in the outbox.</param>
sealed class Client(string address, string mailDirectory, Action publish)
{
    private readonly HttpClient _http = new(new HttpClientHandler { UseCookies = false }) { BaseAddress = new Uri(address) };

    /// <summary>Client address that requests claim, through the trusted local proxy. Null: the real address, 127.0.0.1.</summary>
    public string? From { get; set; }

    public async Task<Reply> Send(HttpMethod method, string path, object? body = null, string? token = null, string? cookie = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, $"/api/v1/auth/{path}");
        if (body is not null) request.Content = JsonContent.Create(body);
        if (token is not null) request.Headers.Add("Authorization", $"Bearer {token}");
        if (cookie is not null) request.Headers.Add("Cookie", $"{AuthController.RefreshCookie}={cookie}");
        if (csrf) request.Headers.Add(RequireCsrfHeaderAttribute.Header, "1");
        if (From is not null) request.Headers.Add("X-Forwarded-For", From);
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var header = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.Single() : null;
        return new(response.StatusCode, text.Length == 0 ? null : JsonDocument.Parse(text).RootElement, header?.Split(';')[0].Split('=', 2)[1], header);
    }

    public Task<Reply> Post(string path, object? body = null, string? cookie = null, bool csrf = true) => Send(HttpMethod.Post, path, body, null, cookie, csrf);
    public Task<Reply> Sessions(string? token, string query = "") => Send(HttpMethod.Get, "sessions" + query, token: token);
    public Task<Reply> Register(string email, string password) => Post("register", new { email, password, displayName = "Test" });
    public Task<Reply> Login(string email, string password) => Post("login", new { email, password });

    public List<MimeMessage> Mails(string to)
    {
        publish();
        return [.. Directory.EnumerateFiles(mailDirectory, "*.eml").Order()
        .Select(f => MimeMessage.Load(f)).Where(m => m.To.Mailboxes.Single().Address == to)];
    }

    /// <summary>Waits for an email that is prepared in the background.</summary>
    public async Task<MimeMessage?> WaitForMail(string to, string subject, int count = 1)
    {
        for (var i = 0; i < 100; i++, await Task.Delay(50))
            if (Mails(to).Where(m => m.Subject == subject).ToList() is { } found && found.Count >= count) return found[^1];
        return null;
    }

    public Task<Reply> Verify(Reply login, string code) =>
        Post("mfa/verify", new { challengeId = login.Body!.Value.GetProperty("challengeId").GetString(), code });
    public Task<Reply> Enrol(string token, string password) => Send(HttpMethod.Post, "mfa/enrol", new { password }, token);
    public Task<Reply> Confirm(string token, string code) => Send(HttpMethod.Post, "mfa/confirm", new { code }, token);

    public string LastToken(string to) => Mails(to)[^1].TextBody!.Split("#token=")[1].Split('\n')[0].Trim();

    public async Task CreateUser(string email, string password)
    {
        await Register(email, password);
        await Post("verify-email", new { token = LastToken(email), password });
    }
}

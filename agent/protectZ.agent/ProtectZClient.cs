using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace protectZ.agent;

public sealed record Instructions(int ConfigVersion, Guid? ResyncId);

public sealed record DirectorySettings(Guid Id, string Path, IReadOnlyList<string> Exclude);

public sealed record Settings(int Version, IReadOnlyList<DirectorySettings> Directories);

public sealed record DirectoryReport(Guid Id, string Status, string? Detail, DateTimeOffset? CheckedAt);

public sealed record HeartbeatReport(
    string Version, string? BinarySha256, int QueuedEvents, int SkippedFiles, Guid? ResyncDone, IReadOnlyList<DirectoryReport> Directories);

[JsonSerializable(typeof(FileEvent))]
internal sealed partial class QueueJson : JsonSerializerContext;

/// <summary>What the agent reports. The number is given by the queue.</summary>
public sealed record FileEvent(
    long Sequence, Guid DirectoryId, string Type, string? Path, string? Sha256, long? Size, string? Mode, string? Owner, Guid? ScanId, DateTimeOffset OccurredAt);

public sealed record EventsAccepted(long AcceptedThrough, Instructions Instructions);

/// <summary>protectZ does not know this agent, or it was revoked. Trying again does not help.</summary>
public sealed class AgentRefusedException(string message) : Exception(message);

/// <summary>Talks to protectZ. The agent always asks; nothing can connect to it.</summary>
public sealed class ProtectZClient(HttpClient http, Uri server, DeviceIdentity identity) : IDisposable
{
    private const string BasePath = "/api/agent/v1/";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _one = new(1, 1);
    private DeviceIdentity _identity = identity;
    private TimeSpan _clockOffset;
    private long _lastTime;

    public DeviceIdentity Identity => _identity;

    /// <summary>Handlers that do not follow redirects: a redirect could lead a signed request elsewhere.</summary>
    public static HttpClient CreateHttp() => new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(10) })
    {
        Timeout = TimeSpan.FromSeconds(60),
    };

    public async Task<DeviceIdentity> EnrolAsync(string token, string hostName, string version, string? binarySha256, CancellationToken ct)
    {
        var answer = await SendAsync<JsonElement>(HttpMethod.Post, "enrol", new
        {
            token, certificate = Convert.ToBase64String(_identity.Certificate), hostName, platform = OperatingSystem.IsWindows() ? "windows" : "linux", version, binarySha256,
        }, ct);
        return _identity = _identity.For(answer.GetProperty("organizationId").GetGuid(), answer.GetProperty("agentId").GetGuid());
    }

    /// <summary>Tells protectZ about the next certificate with the current key, and uses it from then on.</summary>
    /// <param name="save">Runs before the new key is used, so that it cannot be lost.</param>
    public async Task RenewAsync(DateTimeOffset now, Action<DeviceIdentity> save, CancellationToken ct)
    {
        var next = DeviceIdentity.Create(now, _identity.OrganizationId, _identity.AgentId);
        await SendAsync<JsonElement?>(HttpMethod.Post, "renew", new { certificate = Convert.ToBase64String(next.Certificate) }, ct);
        save(next);
        _identity = next;
    }

    public Task<Instructions> HeartbeatAsync(HeartbeatReport report, CancellationToken ct) => SendAsync<Instructions>(HttpMethod.Post, "heartbeat", report, ct);

    public Task<Settings> SettingsAsync(CancellationToken ct) => SendAsync<Settings>(HttpMethod.Get, "settings", null, ct);

    public Task<EventsAccepted> SendAsync(IReadOnlyList<FileEvent> events, CancellationToken ct) =>
        SendAsync<EventsAccepted>(HttpMethod.Post, "events", new { events }, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string name, object? body, CancellationToken ct)
    {
        // One at a time: protectZ refuses a request whose time is not later than that of the one before.
        await _one.WaitAsync(ct);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var request = Signed(method, BasePath + name, body is null ? [] : JsonSerializer.SerializeToUtf8Bytes(body, Json));
                using var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                    return response.StatusCode == HttpStatusCode.NoContent ? default! : (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;

                var (code, detail) = await ReadProblemAsync(response, ct);
                // The clock of this server is wrong. Signed again with the time of the answer.
                if (code == "agent_clock" && attempt == 0 && response.Headers.Date is { } serverTime)
                {
                    _clockOffset = serverTime - DateTimeOffset.UtcNow;
                    _lastTime = 0;
                    continue;
                }
                if (code is "agent_refused" or "invalid_enrollment_token") throw new AgentRefusedException(detail);
                throw new HttpRequestException($"{name}: {(int)response.StatusCode} {code} {detail}", null, response.StatusCode);
            }
        }
        finally { _one.Release(); }
    }

    private HttpRequestMessage Signed(HttpMethod method, string path, byte[] body)
    {
        _lastTime = Math.Max(_lastTime + 1, (DateTimeOffset.UtcNow + _clockOffset).ToUnixTimeMilliseconds());
        var text = string.Create(CultureInfo.InvariantCulture, $"{method.Method}\n{path}\n{_lastTime}\n{Convert.ToHexStringLower(SHA256.HashData(body))}");
        var request = new HttpRequestMessage(method, new Uri(server, path));
        if (method != HttpMethod.Get)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }
        request.Headers.Add("X-Agent-Organization", _identity.OrganizationId.ToString());
        request.Headers.Add("X-Agent-Id", _identity.AgentId.ToString());
        request.Headers.Add("X-Agent-Time", _lastTime.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("X-Agent-Signature", Convert.ToBase64String(_identity.Key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256)));
        return request;
    }

    private static async Task<(string? Code, string Detail)> ReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return (problem.TryGetProperty("code", out var code) ? code.GetString() : null, problem.TryGetProperty("detail", out var detail) ? detail.GetString() ?? "" : "");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { return (null, ""); }
    }

    public void Dispose() => _one.Dispose();
}

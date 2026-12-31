using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using protectZ.api.Common;
using protectZ.application.Modules.FileIntegrity;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.FileIntegrity;
using ValidationException = protectZ.domain.Common.Exceptions.ValidationException;

namespace protectZ.api.Modules.FileIntegrity;

/// <summary>
/// For agents only (spec 005). There is no user and no access token: every request is signed with the key of the agent's
/// device certificate, and the service checks the signature before anything else.
/// </summary>
[ApiController]
[AllowAnonymous]
[SignedByAgent]
[RequestSizeLimit(MaxBody)]
[Route(BasePath)]
public sealed class AgentIngressController(IAgentIngress ingress) : ControllerBase
{
    public const string BasePath = "api/agent/v1";
    public const int MaxEvents = 500;
    private const int MaxBody = 1024 * 1024;

    [HttpPost("enrol"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    public async Task<AgentEnrolResponse> Enrol(AgentEnrolRequest request, CancellationToken ct)
    {
        var agent = await ingress.EnrolAsync(Signed(), request.Token, AgentInput.Base64(request.Certificate, "certificate"), new AgentHost(
            request.HostName.Trim(), EnumInput.Parse<AgentPlatform>(request.Platform, "platform"), request.Version, AgentInput.Hash(request.BinarySha256, "binarySha256")), ct);
        return new(agent.OrganizationId, agent.AgentId);
    }

    [HttpPost("renew")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Renew(AgentRenewRequest request, CancellationToken ct)
    {
        await ingress.RenewAsync(Signed(), AgentInput.Base64(request.Certificate, "certificate"), ct);
        return NoContent();
    }

    [HttpPost("heartbeat")]
    public Task<AgentInstructions> Heartbeat(AgentHeartbeatRequest request, CancellationToken ct) =>
        ingress.HeartbeatAsync(Signed(), new Heartbeat(request.Version, AgentInput.Hash(request.BinarySha256, "binarySha256"), request.QueuedEvents, request.SkippedFiles,
            request.ResyncDone, [.. (request.Directories ?? []).Select(d => new DirectoryReport(d.Id, EnumInput.Parse<DirectoryStatus>(d.Status, "directories.status"), d.Detail, d.CheckedAt))]), ct);

    [HttpGet("settings")]
    public Task<AgentSettings> Settings(CancellationToken ct) => ingress.SettingsAsync(Signed(), ct);

    [HttpPost("events")]
    public Task<EventsAccepted> Events(AgentEventsRequest request, CancellationToken ct) =>
        ingress.StoreAsync(Signed(), [.. request.Events.Select(e => e.ToEvent())], ct);

    private AgentRequest Signed() => (AgentRequest)HttpContext.Items[SignedByAgentAttribute.Key]!;
}

/// <summary>
/// Reads the headers of a signed request and calculates the hash of its body, before the body is parsed. It decides
/// nothing: IAgentIngress checks the signature with the agent's key.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class SignedByAgentAttribute : Attribute, IAsyncResourceFilter
{
    internal const string Key = "AgentRequest";
    public const string OrganizationHeader = "X-Agent-Organization";
    public const string AgentHeader = "X-Agent-Id";
    public const string TimeHeader = "X-Agent-Time";
    public const string SignatureHeader = "X-Agent-Signature";

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var headers = http.Request.Headers;
        // An agent that enrols has no IDs yet; the service then uses the token instead.
        _ = Guid.TryParse(headers[OrganizationHeader], out var organizationId);
        _ = Guid.TryParse(headers[AgentHeader], out var agentId);
        var signature = new byte[128];
        if (!long.TryParse(headers[TimeHeader], NumberStyles.None, CultureInfo.InvariantCulture, out var time)
            || headers[SignatureHeader].ToString() is not { Length: > 0 and <= 128 } text || !Convert.TryFromBase64String(text, signature, out var length))
            throw new UnauthenticatedException("Requests of agents must be signed.", "agent_refused");

        http.Request.EnableBuffering();
        var body = await SHA256.HashDataAsync(http.Request.Body, http.RequestAborted);
        http.Request.Body.Position = 0;
        http.Items[Key] = new AgentRequest(organizationId, agentId, time, signature[..length], http.Request.Method, http.Request.Path.Value!, body, http.TraceIdentifier);
        await next();
    }
}

internal static class AgentInput
{
    public static byte[] Base64(string text, string field)
    {
        try { return Convert.FromBase64String(text); }
        catch (FormatException) { throw new ValidationException(field, "Not valid base64."); }
    }

    public static byte[]? Hash(string? hex, string field) =>
        hex is null ? null : IsHash(hex) ? Convert.FromHexString(hex) : throw new ValidationException(field, "Not a SHA-256 value.");

    public static bool IsHash(string? hex) => hex is { Length: 64 } && hex.All(char.IsAsciiHexDigit);
}

public sealed record AgentEnrolRequest(
    [Required, MaxLength(200)] string Token, [Required, MaxLength(4000)] string Certificate,
    [Required, StringLength(255, MinimumLength = 1), NoControlCharacters] string HostName, [Required, MaxLength(20)] string Platform,
    [Required, MaxLength(50), NoControlCharacters] string Version, string? BinarySha256);

public sealed record AgentEnrolResponse(Guid OrganizationId, Guid AgentId);

public sealed record AgentRenewRequest([Required, MaxLength(4000)] string Certificate);

public sealed record AgentDirectoryReport(Guid Id, [Required, MaxLength(20)] string Status, [MaxLength(300), NoControlCharacters] string? Detail, DateTimeOffset? CheckedAt);

public sealed record AgentHeartbeatRequest(
    [Required, MaxLength(50), NoControlCharacters] string Version, string? BinarySha256, [Range(0, int.MaxValue)] int QueuedEvents,
    [Range(0, int.MaxValue)] int SkippedFiles, Guid? ResyncDone, [MaxLength(100)] IReadOnlyList<AgentDirectoryReport>? Directories);

public sealed record AgentEventsRequest([Required, MinLength(1), MaxLength(AgentIngressController.MaxEvents)] IReadOnlyList<AgentEventRequest> Events);

/// <param name="Type">file, deleted, scan_started or scan_completed.</param>
/// <param name="Path">Relative to the directory, with "/".</param>
public sealed record AgentEventRequest(
    [Range(1, long.MaxValue)] long Sequence, Guid DirectoryId, [Required, MaxLength(20)] string Type, string? Path, string? Sha256, long? Size,
    [MaxLength(20), NoControlCharacters] string? Mode, [MaxLength(200), NoControlCharacters] string? Owner, Guid? ScanId, DateTimeOffset OccurredAt)
{
    /// <summary>In the database index. Longer ones are not sent by the agent.</summary>
    public const int MaxPathBytes = 2000;

    /// <summary>Everything is checked here, so that processing later cannot fail because of what an agent sent.</summary>
    public AgentEvent ToEvent()
    {
        var type = EnumInput.Parse<AgentEventType>(Type, "events.type");
        var ofFile = type is AgentEventType.File or AgentEventType.Deleted;
        // NUL cannot be stored. Other control characters are allowed in file names on Linux, and JSON keeps them harmless.
        if (ofFile && (string.IsNullOrEmpty(Path) || Path.Contains('\0') || System.Text.Encoding.UTF8.GetByteCount(Path) > MaxPathBytes
                || Path.StartsWith('/') || Path.Split('/').Any(p => p is "" or "." or "..")))
            throw new ValidationException("events.path", $"A path is relative, without \"..\", and has at most {MaxPathBytes} bytes.");
        if (type == AgentEventType.File && (!AgentInput.IsHash(Sha256) || Size is null or < 0)) throw new ValidationException("events", "A file needs sha256 and size.");
        if (!ofFile && ScanId is null) throw new ValidationException("events", "A comparison needs a scanId.");
        return new(Sequence, DirectoryId, type, ofFile ? Path : null, Sha256, Size, Mode, Owner, ScanId, OccurredAt.ToUniversalTime());
    }
}

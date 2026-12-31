using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Organizations;

namespace protectZ.api.Modules.Organizations;

public sealed record AuditLogQuery(
    [MaxLength(100), NoControlCharacters] string? Action, Guid? ActorId, Guid? TargetId, DateTimeOffset? From, DateTimeOffset? To);

public sealed record AuditLogResponse(
    Guid Id, long Sequence, DateTimeOffset CreatedAt, string Action, string ActorType, Guid? ActorId, string? ActorName,
    string TargetType, Guid? TargetId, string? TargetName, JsonElement Data, string CorrelationId, string Hash)
{
    public static AuditLogResponse From(AuditLogInfo info)
    {
        var a = info.Entry;
        using var data = JsonDocument.Parse(a.Data);
        return new(a.Id, a.ChainSeq, a.CreatedAt, a.Action, EnumText.ToText(a.ActorType), a.ActorId, info.ActorName,
            a.TargetType, a.TargetId, info.TargetName, data.RootElement.Clone(), a.CorrelationId, Convert.ToHexStringLower(a.Hash));
    }
}

[ApiController]
[Route("api/v1/audit-logs")]
public sealed class AuditLogsController(IAuditLogService audit) : ControllerBase
{
    [HttpGet]
    public async Task<Page<AuditLogResponse>> List(
        [OrganizationHeader] Guid organizationId, [FromQuery] AuditLogQuery query, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        var filter = new AuditLogFilter(query.Action, query.ActorId, query.TargetId, query.From, query.To);
        return (await audit.ListAsync(organizationId, HttpContext.Actor(), filter, size, after, ct)).Map(AuditLogResponse.From);
    }

    /// <summary>Reads the whole log, so it has the stricter rate limit.</summary>
    [HttpGet("verification"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    public Task<AuditChainStatus> Verify([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        audit.VerifyAsync(organizationId, HttpContext.Actor(), ct);
}

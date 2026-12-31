using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations;

namespace protectZ.api.Modules.Organizations;

/// <summary>Organizations for platform operators (CL-21): names and counts, none of their data.</summary>
[ApiController]
[Route("api/v1/platform/organizations")]
public sealed class PlatformOrganizationsController(IPlatformAccess access, IPlatformOrganizationService organizations) : ControllerBase
{
    [HttpGet]
    public async Task<Page<PlatformOrganizationResponse>> List([MaxLength(100), NoControlCharacters] string? search, int? limit, string? cursor, CancellationToken ct)
    {
        await access.RequireOperatorAsync(User.UserId(), User.SessionId(), ct);
        var (size, after) = Paging.Parse(limit, cursor);
        return (await organizations.ListAsync(search, size, after, ct)).Map(PlatformOrganizationResponse.From);
    }

    /// <summary>Checks the hash chain of the organization's audit log, without showing entries.</summary>
    [HttpGet("{id:guid}/audit-verification")]
    public async Task<AuditChainStatus> VerifyAudit(Guid id, CancellationToken ct)
    {
        await access.RequireOperatorAsync(User.UserId(), User.SessionId(), ct);
        return await organizations.VerifyAuditAsync(id, ct);
    }
}

public sealed record PlatformOrganizationResponse(
    Guid Id, string Name, string Slug, string Kind, string Status, DateTimeOffset CreatedAt, long Members, long Assets)
{
    public static PlatformOrganizationResponse From(PlatformOrganization o) => new(
        o.Id, o.Name, o.Slug, EnumText.ToText(o.Kind), EnumText.ToText(o.Status), o.CreatedAt, o.Members, o.Assets);
}

using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations;

/// <summary>An organization as platform operators see it: names and counts, none of its data.</summary>
public sealed record PlatformOrganization(
    Guid Id, string Name, string Slug, OrganizationKind Kind, OrganizationStatus Status, DateTimeOffset CreatedAt, long Members, long Assets);

/// <summary>Organizations for platform operators (CL-21). Callers check IPlatformAccess first.</summary>
public interface IPlatformOrganizationService
{
    /// <param name="search">Part of the name or slug.</param>
    Task<Page<PlatformOrganization>> ListAsync(string? search, int limit, Cursor? after, CancellationToken ct);

    /// <summary>Recalculates the hash chain of an organization's audit log. Returns numbers and a hash, no entries.</summary>
    Task<AuditChainStatus> VerifyAuditAsync(Guid organizationId, CancellationToken ct);
}

/// <summary>
/// Through sm_ops, which may list organizations but not read their rows. The counts come from the database function
/// platform_organization_usage, which returns numbers only.
/// </summary>
public sealed class PlatformOrganizationService(OpsDbContext db) : IPlatformOrganizationService
{
    private sealed record Usage(Guid OrganizationId, long Members, long Assets);

    public async Task<Page<PlatformOrganization>> ListAsync(string? search, int limit, Cursor? after, CancellationToken ct)
    {
        var organizations = db.Set<Organization>().IgnoreQueryFilters();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            organizations = organizations.Where(o => EF.Functions.ILike(o.Name, pattern, "\\") || EF.Functions.ILike(o.Slug, pattern, "\\"));
        }
        var page = await organizations.ToPageAsync(after, limit, ct);
        var ids = page.Items.Select(o => o.Id).ToArray();
        var usage = ids.Length == 0 ? [] : await db.Database
            .SqlQuery<Usage>($"SELECT organization_id, members, assets FROM public.platform_organization_usage({ids})")
            .ToDictionaryAsync(u => u.OrganizationId, ct);
        return page.Map(o => new PlatformOrganization(
            o.Id, o.Name, o.Slug, o.Kind, o.Status, o.CreatedAt, usage.GetValueOrDefault(o.Id)?.Members ?? 0, usage.GetValueOrDefault(o.Id)?.Assets ?? 0));
    }

    public async Task<AuditChainStatus> VerifyAuditAsync(Guid organizationId, CancellationToken ct)
    {
        if (!await db.Set<Organization>().IgnoreQueryFilters().AnyAsync(o => o.Id == organizationId, ct)) throw new NotFoundException("No such organization.");
        return await db.Database.SqlQuery<AuditChainStatus>(
            $"SELECT valid, entries, first_invalid_sequence, last_sequence, last_hash FROM public.platform_audit_check({organizationId})").SingleAsync(ct);
    }
}

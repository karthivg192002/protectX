using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations.Contracts;

/// <summary>For background jobs, which then work in one tenant session after the other.</summary>
public interface IOrganizationList
{
    Task<IReadOnlyList<Guid>> ActiveAsync(CancellationToken ct);
}

public sealed class OrganizationList(OpsDbContext db) : IOrganizationList
{
    public async Task<IReadOnlyList<Guid>> ActiveAsync(CancellationToken ct) =>
        await db.Set<Organization>().IgnoreQueryFilters().Where(o => o.Status == OrganizationStatus.Active).Select(o => o.Id).ToListAsync(ct);
}

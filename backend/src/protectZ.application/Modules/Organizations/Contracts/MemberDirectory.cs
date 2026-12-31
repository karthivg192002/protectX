using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations.Contracts;

/// <param name="UserId">Active member.</param>
/// <param name="Permissions">Of all their roles together. MFA is not considered, because nobody is signed in here.</param>
public sealed record MemberAccess(Guid UserId, IReadOnlySet<string> Permissions);

/// <summary>Who belongs to an organization, for work that no user asked for, such as sending alerts.</summary>
public interface IMemberDirectory
{
    /// <param name="db">Of a running tenant session.</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyList<MemberAccess>> ListActiveAsync(ProtectZDbContext db, CancellationToken ct);
}

public sealed class MemberDirectory : IMemberDirectory
{
    public async Task<IReadOnlyList<MemberAccess>> ListActiveAsync(ProtectZDbContext db, CancellationToken ct)
    {
        var rows = await (from m in db.Set<OrganizationMember>()
                          join mr in db.Set<MemberRole>() on m.Id equals mr.MemberId
                          join r in db.Set<RoleDefinition>() on mr.RoleId equals r.Id
                          where m.Status == MemberStatus.Active && r.OrganizationId == null
                          select new { m.UserId, r.Key }).ToListAsync(ct);
        return [.. rows.GroupBy(r => r.UserId).Select(g => new MemberAccess(g.Key,
            g.Select(r => EnumText.TryParse<Role>(r.Key)).OfType<Role>().SelectMany(AccessPolicy.PermissionsOf).ToHashSet(StringComparer.Ordinal)))];
    }
}

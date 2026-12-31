using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations;

/// <summary>Queries shared inside the module. All need a tenant session.</summary>
internal static class OrganizationQueries
{
    /// <summary>NO KEY UPDATE lets others still insert rows that point to the organization, such as audit entries.</summary>
    public static Task<int> LockOrganizationAsync(this ProtectZDbContext db, Guid organizationId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM public.organizations WHERE id = {organizationId} FOR NO KEY UPDATE", ct);

    /// <summary>Before changing or removing a member: waits for changes that the member is making right now. Needs the organization lock.</summary>
    public static Task<int> LockMemberAsync(this ProtectZDbContext db, Guid memberId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM public.organization_members WHERE id = {memberId} FOR UPDATE", ct);

    /// <summary>System roles only. A role this version does not know gives no permission.</summary>
    public static async Task<IReadOnlySet<Role>> RolesOfAsync(this ProtectZDbContext db, Guid memberId, CancellationToken ct)
    {
        var keys = await (from mr in db.Set<MemberRole>()
                          join r in db.Set<RoleDefinition>() on mr.RoleId equals r.Id
                          where mr.MemberId == memberId && r.OrganizationId == null
                          select r.Key).ToListAsync(ct);
        return keys.Select(EnumText.TryParse<Role>).OfType<Role>().ToHashSet();
    }

    public static Task<int> CountOwnersAsync(this ProtectZDbContext db, CancellationToken ct) =>
        (from m in db.Set<OrganizationMember>()
         join mr in db.Set<MemberRole>() on m.Id equals mr.MemberId
         join r in db.Set<RoleDefinition>() on mr.RoleId equals r.Id
         where m.Status == MemberStatus.Active && r.OrganizationId == null && r.Key == "owner"
         select m.Id).CountAsync(ct);

    public static async Task<IReadOnlySet<Role>> ResolveRolesAsync(
        this ProtectZDbContext db, IReadOnlyCollection<Guid> roleIds, string field, CancellationToken ct)
    {
        var keys = await db.Set<RoleDefinition>().Where(r => r.OrganizationId == null && roleIds.Contains(r.Id)).Select(r => r.Key).ToListAsync(ct);
        var roles = keys.Select(EnumText.TryParse<Role>).OfType<Role>().ToHashSet();
        return roles.Count == roleIds.Distinct().Count() ? roles : throw new ValidationException(field, "Unknown role.");
    }
}

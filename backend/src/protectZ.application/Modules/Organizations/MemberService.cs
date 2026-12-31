using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Organizations;

public sealed record MemberRoleInfo(Guid Id, string Key, string Name);

public sealed record MemberInfo(
    Guid Id, Guid UserId, string Email, string DisplayName, MemberStatus Status, IReadOnlyList<MemberRoleInfo> Roles, DateTimeOffset CreatedAt);

public interface IMemberService
{
    Task<Page<MemberInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct);

    Task<MemberInfo> GetAsync(Guid organizationId, Actor actor, Guid memberId, CancellationToken ct);

    /// <summary>Replaces all roles of the member.</summary>
    Task<MemberInfo> ChangeRolesAsync(Guid organizationId, Actor actor, Guid memberId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct);

    Task RemoveAsync(Guid organizationId, Actor actor, Guid memberId, CancellationToken ct);
}

public sealed class MemberService(IOrganizationSession organizations, IMembershipService rules, IUserDirectory users) : IMemberService
{
    public Task<Page<MemberInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.MemberRead, async (scope, token) =>
        {
            var page = await scope.Db.Set<OrganizationMember>().ToPageAsync(after, limit, token);
            var members = await DescribeAsync(scope.Db, page.Items, token);
            return new Page<MemberInfo>(members, page.NextCursor);
        }, ct);

    public Task<MemberInfo> GetAsync(Guid organizationId, Actor actor, Guid memberId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.MemberRead, async (scope, token) =>
            (await DescribeAsync(scope.Db, [await FindAsync(scope.Db, memberId, token)], token))[0], ct);

    public Task<MemberInfo> ChangeRolesAsync(
        Guid organizationId, Actor actor, Guid memberId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct) =>
        organizations.RunExclusiveAsync(organizationId, actor, P.MemberManage, async (scope, token) =>
        {
            var db = scope.Db;
            await db.LockMemberAsync(memberId, token);
            var member = await FindAsync(db, memberId, token);
            var newRoles = await db.ResolveRolesAsync(roleIds, "roleIds", token);
            var oldRoles = await db.RolesOfAsync(memberId, token);
            rules.EnsureCanChangeRoles(
                scope.Roles, actor.MfaVerified, oldRoles, newRoles, await db.CountOwnersAsync(token));

            var current = await db.Set<MemberRole>().Where(r => r.MemberId == memberId).ToListAsync(token);
            db.RemoveRange(current.Where(r => !roleIds.Contains(r.RoleId)));
            db.AddRange(roleIds.Distinct().Where(id => current.All(r => r.RoleId != id))
                .Select(id => new MemberRole { OrganizationId = organizationId, MemberId = memberId, RoleId = id }));
            await db.SaveChangesAsync(token);
            if (!oldRoles.SetEquals(newRoles))
                scope.Audit("member.roles_changed", "user", member.UserId, new { from = Names(oldRoles), to = Names(newRoles) });
            return (await DescribeAsync(db, [member], token))[0];
        }, ct);

    public Task RemoveAsync(Guid organizationId, Actor actor, Guid memberId, CancellationToken ct) =>
        organizations.RunExclusiveAsync(organizationId, actor, P.MemberManage, async (scope, token) =>
        {
            await scope.Db.LockMemberAsync(memberId, token);
            var member = await FindAsync(scope.Db, memberId, token);
            var roles = await scope.Db.RolesOfAsync(memberId, token);
            rules.EnsureCanRemove(
                scope.Roles, actor.MfaVerified, roles, await scope.Db.CountOwnersAsync(token));
            scope.Db.Remove(member); // Its roles go with it.
            scope.Audit("member.removed", "user", member.UserId, new { roles = Names(roles) });
            return await scope.Db.SaveChangesAsync(token);
        }, ct);

    private static IEnumerable<string> Names(IReadOnlySet<Role> roles) => roles.Order().Select(EnumText.ToText);

    private static async Task<OrganizationMember> FindAsync(ProtectZDbContext db, Guid memberId, CancellationToken ct) =>
        await db.Set<OrganizationMember>().SingleOrDefaultAsync(m => m.Id == memberId, ct) ?? throw new NotFoundException("No such member.");

    private async Task<IReadOnlyList<MemberInfo>> DescribeAsync(ProtectZDbContext db, IReadOnlyList<OrganizationMember> members, CancellationToken ct)
    {
        var ids = members.Select(m => m.Id).ToList();
        var roles = (await (from mr in db.Set<MemberRole>()
                            join r in db.Set<RoleDefinition>() on mr.RoleId equals r.Id
                            where ids.Contains(mr.MemberId)
                            orderby r.Name
                            select new { mr.MemberId, r.Id, r.Key, r.Name }).ToListAsync(ct)).ToLookup(r => r.MemberId);
        var profiles = await users.GetAsync([.. members.Select(m => m.UserId)], ct);
        return [.. members.Select(m => new MemberInfo(
            m.Id, m.UserId, profiles[m.UserId].Email, profiles[m.UserId].DisplayName, m.Status,
            [.. roles[m.Id].Select(r => new MemberRoleInfo(r.Id, r.Key, r.Name))], m.CreatedAt))];
    }
}

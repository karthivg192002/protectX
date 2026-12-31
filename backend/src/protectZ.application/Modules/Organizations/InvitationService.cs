using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using protectZ.application.Common;
using protectZ.application.Common.Audit;
using protectZ.application.Common.Email;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Organizations;

public sealed record InvitationInfo(Guid Id, string Email, Guid RoleId, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt);

public interface IInvitationService
{
    /// <summary>Sends an invitation. It replaces an open one for the same address.</summary>
    Task<InvitationInfo> InviteAsync(Guid organizationId, Actor actor, string email, Guid roleId, CancellationToken ct);

    /// <summary>Open invitations only.</summary>
    Task<Page<InvitationInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct);

    Task CancelAsync(Guid organizationId, Actor actor, Guid invitationId, CancellationToken ct);

    /// <summary>Makes the actor a member. Works once, before it expires, and only for the invited address.</summary>
    Task AcceptAsync(Actor actor, string token, CancellationToken ct);
}

public sealed class InvitationService(
    IOrganizationSession organizations, ITenantSession tenant, IAuthLookup lookup, IUserDirectory users, IUserQuota quota, IMembershipService rules,
    IEmailComposer emails, IOptions<WebAppOptions> webApp, TimeProvider time) : IInvitationService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private const int MaxPerHour = 50;

    public async Task<InvitationInfo> InviteAsync(Guid organizationId, Actor actor, string email, Guid roleId, CancellationToken ct)
    {
        var address = email.Trim();
        var (secret, hash) = OpaqueToken.Create();
        return await organizations.RunExclusiveAsync(organizationId, actor, P.MemberManage, async (scope, token) =>
        {
            var db = scope.Db;
            var now = time.GetUtcNow();
            // The same rule as for changing roles: only an Owner can make someone an Owner.
            var role = await db.ResolveRolesAsync([roleId], "roleId", token);
            rules.EnsureCanChangeRoles(scope.Roles, actor.MfaVerified, new HashSet<Role>(), role, await db.CountOwnersAsync(token));

            // Tells only about members, whom the actor can see anyway. That an account exists elsewhere is not revealed.
            if (await users.FindByEmailAsync(address, token) is { } user && await db.Set<OrganizationMember>().AnyAsync(m => m.UserId == user.Id, token))
                throw new ConflictException("This person is already a member.", "already_member");
            var since = now.AddHours(-1);
            if (await db.Set<Invitation>().CountAsync(i => i.CreatedAt > since, token) >= MaxPerHour)
                throw new TooManyRequestsException($"An organization can send {MaxPerHour} invitations per hour.", "invitation_limit");

            await quota.UseInvitationAsync(actor, token);

            var replaced = await Open(db, now).Where(i => i.Email == address).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, now), token);
            var created = new Invitation { OrganizationId = organizationId, Email = address, RoleId = roleId, InvitedBy = actor.UserId, TokenHash = hash, ExpiresAt = now + Lifetime };
            db.Add(created);
            await db.SaveChangesAsync(token);
            scope.Audit("invitation.created", "invitation", created.Id, new { role = EnumText.ToText(role.Single()), replacedEarlier = replaced > 0 });
            var organizationName = await db.Set<Organization>().Select(o => o.Name).SingleAsync(token);
            scope.Publish(emails.Compose(address, "You are invited to an organization",
                $"You are invited to join \"{WithoutLinks(organizationName)}\" on protectZ. Sign in or register with this address, then open the link. "
                + $"It works once, for 7 days:\n\n{webApp.Value.PageUrl("invitations/accept")}#token={secret}\n\n"
                + "If you do not know this organization, ignore this email.", created.ExpiresAt));
            return Info(created);
        }, ct);
    }

    public Task<Page<InvitationInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.MemberManage, async (scope, token) =>
            (await Open(scope.Db, time.GetUtcNow()).ToPageAsync(after, limit, token)).Map(Info), ct);

    public Task CancelAsync(Guid organizationId, Actor actor, Guid invitationId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.MemberManage, async (scope, token) =>
        {
            var now = time.GetUtcNow();
            var changed = await Open(scope.Db, now).Where(i => i.Id == invitationId).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, now), token);
            if (changed == 0) throw new NotFoundException("No such open invitation.");
            scope.Audit("invitation.cancelled", "invitation", invitationId, new { });
            return changed;
        }, ct);

    public async Task AcceptAsync(Actor actor, string token, CancellationToken ct)
    {
        var hash = OpaqueToken.Hash(token);
        var found = await lookup.ForInvitationAsync(hash, (db, stop) => db.Set<Invitation>().IgnoreQueryFilters()
            .Where(i => i.TokenHash == hash).Select(i => new { i.Id, i.OrganizationId, i.Email, i.RoleId, i.InvitedBy }).SingleOrDefaultAsync(stop), ct)
            ?? throw InvalidLink();
        // The address was verified at registration. Whoever else gets the link cannot use it.
        var user = (await users.GetAsync([actor.UserId], ct))[actor.UserId];
        if (!string.Equals(user.Email, found.Email, StringComparison.OrdinalIgnoreCase))
            throw new ForbiddenException("This invitation is for another email address. Sign in with that address.", "invitation_for_other_address");

        // The invitation itself is the permission, so this uses the tenant session directly.
        await tenant.RunAsync(found.OrganizationId, async (db, stop) =>
        {
            var now = time.GetUtcNow();
            await db.LockOrganizationAsync(found.OrganizationId, stop);
            if (!await db.Set<Organization>().AnyAsync(o => o.Status == OrganizationStatus.Active, stop)) throw InvalidLink();
            // One statement, so the invitation cannot be used twice.
            var used = await Open(db, now).Where(i => i.Id == found.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.AcceptedAt, now), stop);
            if (used == 0) throw InvalidLink();
            if (found.InvitedBy is { } inviter && !await CouldStillInviteAsync(db, inviter, found.RoleId, stop)) throw InvalidLink();
            if (await db.Set<OrganizationMember>().AnyAsync(m => m.UserId == actor.UserId, stop))
                throw new ConflictException("You are already a member.", "already_member");

            var member = new OrganizationMember { OrganizationId = found.OrganizationId, UserId = actor.UserId };
            db.AddRange(member, new MemberRole { OrganizationId = found.OrganizationId, MemberId = member.Id, RoleId = found.RoleId });
            await db.SaveChangesAsync(stop);
            var roles = await db.RolesOfAsync(member.Id, stop);
            db.Add(actor.Entry(found.OrganizationId, "invitation.accepted", "invitation", found.Id, new { role = roles.Select(EnumText.ToText).Single() }));
            return await db.SaveChangesAsync(stop);
        }, ct);
    }

    /// <summary>
    /// False if the inviter has left or lost the right to grant this role since then (review finding R10). Whether they
    /// have MFA on right now does not matter: they had it when they sent the invitation.
    /// </summary>
    private async Task<bool> CouldStillInviteAsync(ProtectZDbContext db, Guid inviter, Guid roleId, CancellationToken ct)
    {
        var member = await db.Set<OrganizationMember>().Where(m => m.UserId == inviter && m.Status == MemberStatus.Active)
            .Select(m => (Guid?)m.Id).SingleOrDefaultAsync(ct);
        if (member is null) return false;
        var role = await db.ResolveRolesAsync([roleId], "roleId", ct);
        try { rules.EnsureCanChangeRoles(await db.RolesOfAsync(member.Value, ct), true, new HashSet<Role>(), role, await db.CountOwnersAsync(ct)); }
        catch (ForbiddenException) { return false; }
        return true;
    }

    private static IQueryable<Invitation> Open(ProtectZDbContext db, DateTimeOffset now) =>
        db.Set<Invitation>().Where(i => i.AcceptedAt == null && i.ExpiresAt > now);

    private static InvitationInfo Info(Invitation i) => new(i.Id, i.Email, i.RoleId, i.ExpiresAt, i.CreatedAt);

    /// <summary>Anyone can choose an organization name, and mail programs turn addresses in it into links.</summary>
    private static string WithoutLinks(string name)
    {
        var text = new string([.. name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '&' or '\'' ? c : ' ')]);
        return text.Length > 80 ? text[..80] : text;
    }

    private static ValidationException InvalidLink() => new("token", "The invitation is not valid or has expired. Ask for a new one.");
}

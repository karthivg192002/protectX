using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Audit;
using protectZ.application.Common.Idempotency;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Audit;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations.Contracts;

/// <summary>What authorized work receives. Roles are those of the actor in this organization.</summary>
public sealed record OrganizationScope(ProtectZDbContext Db, Guid OrganizationId, Guid MemberId, Actor Actor, IReadOnlySet<Role> Roles)
{
    internal List<AuditLog> AuditEntries { get; } = [];
    internal List<MessageData> Messages { get; } = [];

    /// <summary>
    /// Records a change. Every change of tenant data needs one. It is saved after the work, in the same transaction, so
    /// there is never a change without its entry or the reverse. <see cref="AuditTrail.Entry"/> describes the parameters.
    /// </summary>
    public void Audit(string action, string targetType, Guid targetId, object data) =>
        AuditEntries.Add(Actor.Entry(OrganizationId, action, targetType, targetId, data));

    /// <summary>Tells other modules about a change. The message is saved in the same transaction and sent after it.</summary>
    public void Publish(MessageData message) => Messages.Add(message);
}

/// <summary>
/// The way every module reaches an organization's data for a user. Membership, permission and work share one transaction
/// that is limited to the organization, so nothing can run without a check.
/// </summary>
public interface IOrganizationSession
{
    /// <param name="organizationId">Untrusted: comes from the request.</param>
    /// <param name="actor">Signed-in user.</param>
    /// <param name="permission">A constant of <see cref="domain.Modules.Organizations.Contracts.Permissions"/>.</param>
    /// <param name="work">Runs only if the actor has the permission.</param>
    /// <param name="ct">Cancellation.</param>
    /// <exception cref="NotFoundException">Not an active member, or no such organization: the answer is the same.</exception>
    /// <exception cref="ForbiddenException">Member without the permission, or MFA is missing for a privileged role.</exception>
    Task<T> RunAsync<T>(
        Guid organizationId, Actor actor, string permission, Func<OrganizationScope, CancellationToken, Task<T>> work, CancellationToken ct);

    /// <summary>
    /// For changes to members and roles. They run one after the other within an organization, and the actor's own roles
    /// are read after waiting. Otherwise two Owners could remove each other at the same moment.
    /// </summary>
    Task<T> RunExclusiveAsync<T>(
        Guid organizationId, Actor actor, string permission, Func<OrganizationScope, CancellationToken, Task<T>> work, CancellationToken ct);
}

public sealed class OrganizationSession(
    ITenantSession tenant, IdempotencyContext idempotency, IOrganizationRequestLimit limit, TimeProvider time) : IOrganizationSession
{
    public Task<T> RunAsync<T>(
        Guid organizationId, Actor actor, string permission, Func<OrganizationScope, CancellationToken, Task<T>> work, CancellationToken ct) =>
        RunAsync(organizationId, actor, permission, false, work, ct);

    public Task<T> RunExclusiveAsync<T>(
        Guid organizationId, Actor actor, string permission, Func<OrganizationScope, CancellationToken, Task<T>> work, CancellationToken ct) =>
        RunAsync(organizationId, actor, permission, true, work, ct);

    private async Task<T> RunAsync<T>(
        Guid organizationId, Actor actor, string permission, bool exclusive, Func<OrganizationScope, CancellationToken, Task<T>> work,
        CancellationToken ct)
    {
        if (organizationId == Guid.Empty) throw NotFound();
        ForbiddenException? refusal = null;
        try { return await tenant.RunAsync(organizationId, AuthorizedAsync, ct); }
        catch (ForbiddenException e) when (e == refusal)
        {
            await tenant.RunAsync(organizationId, (db, token) => RecordRefusalAsync(db, organizationId, actor, permission, e.Code, token), ct);
            throw;
        }

        async Task<T> AuthorizedAsync(ProtectZDbContext db, CancellationToken token)
        {
            if (exclusive) await db.LockOrganizationAsync(organizationId, token);
            var memberId = await db.Set<OrganizationMember>()
                .Where(m => m.UserId == actor.UserId && m.Status == MemberStatus.Active
                    && db.Set<Organization>().Any(o => o.Id == m.OrganizationId && o.Status == OrganizationStatus.Active))
                .Select(m => (Guid?)m.Id).SingleOrDefaultAsync(token) ?? throw NotFound();
            // A change waits for whoever removes this member or changes their roles, and they wait for it (review finding R9).
            // Reading does not lock, because a lock is a write.
            if (!permission.EndsWith(".read", StringComparison.Ordinal))
            {
                var stillThere = await db.Database.SqlQuery<int>(
                    $"SELECT 1 AS \"Value\" FROM public.organization_members WHERE id = {memberId} AND status = 'active' FOR SHARE").ToListAsync(token);
                if (stillThere.Count == 0) throw NotFound();
            }
            var roles = await db.RolesOfAsync(memberId, token);

            if (!AccessPolicy.IsAllowed(roles, actor.MfaVerified, permission))
            {
                throw refusal = AccessPolicy.IsAllowed(roles, true, permission)
                    ? new ForbiddenException("Your role requires two-step sign-in. Set it up, or sign in with it.", "mfa_required")
                    : new ForbiddenException("You do not have permission to do this.");
            }
            await limit.EnforceAsync(organizationId, token);

            // After the checks, so a repeated request is refused when the permission was taken away in the meantime.
            var repeatable = idempotency.Take();
            if (repeatable is not null
                && await db.ClaimAsync(organizationId, actor.UserId, repeatable, time.GetUtcNow(), token) is { } earlier)
            {
                idempotency.Replayed = true;
                return IdempotencyStore.Restore<T>(earlier);
            }

            var scope = new OrganizationScope(db, organizationId, memberId, actor, roles);
            var result = await work(scope, token);
            if (scope.AuditEntries.Count > 0 || scope.Messages.Count > 0)
            {
                foreach (var message in scope.Messages) db.AddMessage(organizationId, actor.CorrelationId, message);
                db.AddRange(scope.AuditEntries);
                await db.SaveChangesAsync(token);
            }
            if (repeatable is not null) await db.SaveResultAsync(actor.UserId, repeatable, result, token);
            return result;
        }
    }

    /// <summary>
    /// Records that a member tried something they may not do, once an hour for each member and permission, so that
    /// repeated requests cannot fill the log. In its own transaction, because the one of the request was rolled back.
    /// </summary>
    private async Task<bool> RecordRefusalAsync(
        ProtectZDbContext db, Guid organizationId, Actor actor, string permission, string reason, CancellationToken ct)
    {
        var key = $"refusal:{organizationId}:{actor.UserId}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var entry = actor.Entry(organizationId, RefusedAction, "organization", organizationId, new { permission, reason });
        var since = time.GetUtcNow().AddHours(-1);
        var recent = await db.Set<AuditLog>()
            .Where(a => a.Action == RefusedAction && a.ActorId == actor.UserId && a.CreatedAt > since).Select(a => a.Data).ToListAsync(ct);
        if (recent.Any(data => JsonElement.DeepEquals(JsonElement.Parse(data), JsonElement.Parse(entry.Data)))) return false;
        db.Add(entry);
        return await db.SaveChangesAsync(ct) > 0;
    }

    private const string RefusedAction = "access.refused";

    private static NotFoundException NotFound() => new("No such organization.");
}

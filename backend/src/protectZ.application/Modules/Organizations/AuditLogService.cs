using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Audit;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Organizations;

/// <summary>All values are optional. From is included, Until is not.</summary>
public sealed record AuditLogFilter(string? Action, Guid? ActorId, Guid? TargetId, DateTimeOffset? From, DateTimeOffset? Until);

/// <summary>Names are looked up when reading. They are null for system actions, other target types and erased users.</summary>
public sealed record AuditLogInfo(AuditLog Entry, string? ActorName, string? TargetName);

/// <summary>
/// Valid means that no entry was changed, removed from the middle or inserted later. Entries removed from the end can be
/// noticed only by comparing LastSequence and LastHash with values that were noted earlier outside the database.
/// </summary>
public sealed record AuditChainStatus(bool Valid, long Entries, long? FirstInvalidSequence, long? LastSequence, string? LastHash);

public interface IAuditLogService
{
    /// <summary>Newest first.</summary>
    Task<Page<AuditLogInfo>> ListAsync(Guid organizationId, Actor actor, AuditLogFilter filter, int limit, Cursor? after, CancellationToken ct);

    /// <summary>Recalculates the hash chain of the organization.</summary>
    Task<AuditChainStatus> VerifyAsync(Guid organizationId, Actor actor, CancellationToken ct);
}

public sealed class AuditLogService(IOrganizationSession organizations, IUserDirectory users) : IAuditLogService
{
    public Task<Page<AuditLogInfo>> ListAsync(
        Guid organizationId, Actor actor, AuditLogFilter filter, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AuditRead, async (scope, token) =>
        {
            IQueryable<AuditLog> query = scope.Db.Set<AuditLog>();
            if (filter.Action is { } action) query = query.Where(a => a.Action == action);
            if (filter.ActorId is { } actorId) query = query.Where(a => a.ActorId == actorId);
            if (filter.TargetId is { } targetId) query = query.Where(a => a.TargetId == targetId);
            if (filter.From?.ToUniversalTime() is { } from) query = query.Where(a => a.CreatedAt >= from);
            if (filter.Until?.ToUniversalTime() is { } until) query = query.Where(a => a.CreatedAt < until);
            var page = await query.ToPageAsync(after, limit, token);

            var ids = page.Items.SelectMany(a => new[] { UserActor(a), UserTarget(a) }).OfType<Guid>().Distinct().ToList();
            var profiles = await users.GetAsync(ids, token);
            string? NameOf(Guid? id) => id is { } key && profiles.TryGetValue(key, out var user) ? user.DisplayName : null;
            return page.Map(a => new AuditLogInfo(a, NameOf(UserActor(a)), NameOf(UserTarget(a))));
        }, ct);

    public Task<AuditChainStatus> VerifyAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AuditRead, (scope, token) => scope.Db.Database.SqlQuery<AuditChainStatus>($"""
            SELECT count(*) FILTER (WHERE bad) = 0 AS valid, count(*) AS entries,
                   min(chain_seq) FILTER (WHERE bad) AS first_invalid_sequence, max(chain_seq) AS last_sequence,
                   encode((array_agg(hash ORDER BY chain_seq DESC))[1], 'hex') AS last_hash
            FROM (SELECT a.chain_seq, a.hash,
                         a.chain_seq <> row_number() OVER chain OR a.prev_hash IS DISTINCT FROM lag(a.hash) OVER chain
                           OR a.hash <> public.audit_log_hash(a) AS bad
                  FROM public.audit_logs a WHERE a.organization_id = {organizationId}
                  WINDOW chain AS (ORDER BY a.chain_seq)) AS entries
            """).SingleAsync(token), ct);

    private static Guid? UserActor(AuditLog a) => a.ActorType == AuditActorType.User ? a.ActorId : null;

    private static Guid? UserTarget(AuditLog a) => a.TargetType == "user" ? a.TargetId : null;
}

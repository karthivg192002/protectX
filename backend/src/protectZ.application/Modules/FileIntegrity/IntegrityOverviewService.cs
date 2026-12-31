using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.FileIntegrity;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.FileIntegrity;

/// <param name="Suspicious">With those that were confirmed as malicious.</param>
public sealed record ChangesOfDay(DateOnly Date, int Approved, int Unexpected, int Suspicious);

/// <summary>
/// The state of file integrity in numbers. Each is a count of stored rows, and nothing monitored gives zeros: a client must
/// say "not monitored" and not "all good". Open changes are those that nobody approved; those in changing paths are left
/// out of Unexpected, because they raise no alert either.
/// </summary>
/// <param name="Servers">Agents that are not revoked.</param>
/// <param name="Directories">Monitored and not paused, on these servers.</param>
/// <param name="LastComparedAt">The oldest last comparison of these directories. Null if one was never compared.</param>
/// <param name="Days">The last 14 days in UTC, oldest first, with days without changes.</param>
public sealed record IntegrityOverview(
    DateTimeOffset GeneratedAt, int Servers, int ServersReporting, int Directories, int DirectoriesWithBaseline, long Files, int OpenUnexpected,
    int OpenSuspicious, int ConfirmedMalicious, DateTimeOffset? LastComparedAt, IReadOnlyList<ChangesOfDay> Days);

public interface IIntegrityOverviewService
{
    Task<IntegrityOverview> GetAsync(Guid organizationId, Actor actor, CancellationToken ct);
}

public sealed class IntegrityOverviewService(IOrganizationSession organizations, TimeProvider time) : IIntegrityOverviewService
{
    public const int DayCount = 14;

    private sealed record Row(DateOnly Day, string Classification, int Count);

    public Task<IntegrityOverview> GetAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var db = scope.Db;
            var now = time.GetUtcNow();
            var agents = await db.Set<Agent>().Where(a => a.Status != AgentStatus.Revoked).Select(a => new { a.Id, a.Status }).ToListAsync(token);
            var ids = agents.Select(a => a.Id).ToList();
            var directories = await db.Set<MonitoredDirectory>().Where(d => d.Enabled && ids.Contains(d.AgentId))
                .Select(d => new { d.LastScanAt, Trusted = db.Set<IntegrityBaseline>().Any(b => b.DirectoryId == d.Id && b.Status == BaselineStatus.Trusted) }).ToListAsync(token);
            var files = await db.Set<MonitoredFile>().LongCountAsync(f => db.Set<MonitoredDirectory>().Any(d => d.Id == f.DirectoryId && d.Enabled && ids.Contains(d.AgentId)), token);
            var open = await db.Set<FileChangeEvent>().Where(c => c.Classification != ChangeClassification.Approved
                    && !(c.Classification == ChangeClassification.Unexpected && c.ChangingPath))
                .GroupBy(c => c.Classification).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, token);

            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var first = today.AddDays(1 - DayCount);
            var since = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var rows = await db.Database.SqlQuery<Row>($"""
                SELECT (created_at AT TIME ZONE 'UTC')::date AS day, classification, count(*)::int AS count
                FROM public.file_change_events WHERE organization_id = {organizationId} AND created_at >= {since} GROUP BY 1, 2
                """).ToListAsync(token);
            int Count(DateOnly day, params string[] kinds) => rows.Where(r => r.Day == day && kinds.Contains(r.Classification)).Sum(r => r.Count);

            return new IntegrityOverview(
                now, agents.Count, agents.Count(a => a.Status == AgentStatus.Active), directories.Count, directories.Count(d => d.Trusted), files,
                open.GetValueOrDefault(ChangeClassification.Unexpected), open.GetValueOrDefault(ChangeClassification.Suspicious),
                open.GetValueOrDefault(ChangeClassification.ConfirmedMalicious),
                directories.Count == 0 || directories.Any(d => d.LastScanAt is null) ? null : directories.Min(d => d.LastScanAt),
                [.. Enumerable.Range(0, DayCount).Select(i => first.AddDays(i))
                    .Select(d => new ChangesOfDay(d, Count(d, "approved"), Count(d, "unexpected"), Count(d, "suspicious", "confirmed_malicious")))]);
        }, ct);
}

using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.FileIntegrity;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.FileIntegrity;

public sealed record BaselineInfo(IntegrityBaseline Baseline, string? ApprovedByName);

/// <param name="Open">True: only changes that nobody has approved. False: only the others.</param>
public sealed record ChangeFilter(Guid? DirectoryId, ChangeClassification? Classification, bool? Open, string? Search);

public sealed record ChangeInfo(FileChangeEvent Change, string DirectoryPath, string? DecidedByName);

/// <summary>Baselines, changes and the decisions about them.</summary>
public interface IIntegrityService
{
    /// <summary>
    /// Makes the state of the directory as it is now the approved one, and settles its open changes except malicious ones.
    /// </summary>
    /// <remarks>Events that are still on their way are compared with the new baseline when they arrive, so nothing is hidden.</remarks>
    /// <exception cref="ConflictException">The directory was not read completely yet, or holds a file that was confirmed as malicious.</exception>
    Task<BaselineInfo> ApproveBaselineAsync(Guid organizationId, Actor actor, Guid directoryId, string reason, CancellationToken ct);

    /// <summary>Newest first.</summary>
    Task<Page<BaselineInfo>> BaselinesAsync(Guid organizationId, Actor actor, Guid directoryId, int limit, Cursor? after, CancellationToken ct);

    /// <summary>Newest first.</summary>
    Task<Page<ChangeInfo>> ChangesAsync(Guid organizationId, Actor actor, ChangeFilter filter, int limit, Cursor? after, CancellationToken ct);

    /// <summary>Makes the state after the change the expected one for this file.</summary>
    /// <exception cref="ConflictException">The file changed again since.</exception>
    Task<ChangeInfo> ApproveChangeAsync(Guid organizationId, Actor actor, Guid changeId, string reason, CancellationToken ct);

    Task<ChangeInfo> ConfirmMaliciousAsync(Guid organizationId, Actor actor, Guid changeId, string reason, CancellationToken ct);
}

public sealed class IntegrityService(IOrganizationSession organizations, IUserDirectory users, TimeProvider time) : IIntegrityService
{
    public Task<BaselineInfo> ApproveBaselineAsync(Guid organizationId, Actor actor, Guid directoryId, string reason, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            var db = scope.Db;
            var directory = await FindDirectoryAsync(db, directoryId, token);
            await LockAgentWorkAsync(db, directory.AgentId, token);
            await db.Entry(directory).ReloadAsync(token);
            if (directory.FirstScanAt is null)
                throw new ConflictException("The agent has not read the directory completely yet. Try again when it is monitored.", "directory_not_read");

            // It would become part of the expected state, and nobody would be told about it again.
            var malicious = await db.Set<FileChangeEvent>().Where(c => c.DirectoryId == directoryId && c.Classification == ChangeClassification.ConfirmedMalicious
                    && db.Set<MonitoredFile>().Any(f => f.DirectoryId == directoryId && f.Path == c.Path && f.Sha256 == c.NewSha256))
                .Select(c => c.Path).Distinct().OrderBy(p => p).Take(3).ToListAsync(token);
            if (malicious.Count > 0)
                throw new ConflictException($"Remove what was confirmed as malicious from the server first: {string.Join(", ", malicious)}.", "malicious_file_present");

            var now = time.GetUtcNow();
            var earlier = await db.Set<IntegrityBaseline>().Where(b => b.DirectoryId == directoryId).MaxAsync(b => (int?)b.Version, token) ?? 0;
            await db.Set<IntegrityBaseline>().Where(b => b.DirectoryId == directoryId && b.Status == BaselineStatus.Trusted)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BaselineStatus.Superseded), token);
            var baseline = new IntegrityBaseline
            {
                OrganizationId = organizationId, DirectoryId = directoryId, Version = earlier + 1, ApprovedBy = actor.UserId, ApprovedAt = now, Reason = reason.Trim(),
                Files = await db.Set<MonitoredFile>().CountAsync(f => f.DirectoryId == directoryId, token),
            };
            db.Add(baseline);
            await db.SaveChangesAsync(token);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO public.integrity_baseline_files (id, organization_id, baseline_id, path, sha256, size, mode, owner)
                SELECT uuidv7(), organization_id, {baseline.Id}, path, sha256, size, mode, owner FROM public.monitored_files WHERE directory_id = {directoryId}
                """, token);
            var note = $"Baseline {baseline.Version}";
            var settled = await db.Set<FileChangeEvent>()
                .Where(c => c.DirectoryId == directoryId && (c.Classification == ChangeClassification.Unexpected || c.Classification == ChangeClassification.Suspicious))
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Classification, ChangeClassification.Approved).SetProperty(c => c.DecidedBy, actor.UserId)
                    .SetProperty(c => c.DecidedAt, now).SetProperty(c => c.DecisionNote, note), token);
            scope.Audit("baseline.approved", "directory", directoryId, new { version = baseline.Version, files = baseline.Files, settledChanges = settled });
            return new BaselineInfo(baseline, await NameAsync(actor.UserId, token));
        }, ct);

    public Task<Page<BaselineInfo>> BaselinesAsync(Guid organizationId, Actor actor, Guid directoryId, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            await FindDirectoryAsync(scope.Db, directoryId, token);
            var page = await scope.Db.Set<IntegrityBaseline>().Where(b => b.DirectoryId == directoryId).ToPageAsync(after, limit, token);
            var names = await users.GetAsync([.. page.Items.Select(b => b.ApprovedBy).Distinct()], token);
            return page.Map(b => new BaselineInfo(b, names.TryGetValue(b.ApprovedBy, out var user) ? user.DisplayName : null));
        }, ct);

    public Task<Page<ChangeInfo>> ChangesAsync(Guid organizationId, Actor actor, ChangeFilter filter, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            IQueryable<FileChangeEvent> query = scope.Db.Set<FileChangeEvent>();
            if (filter.DirectoryId is { } directoryId) query = query.Where(c => c.DirectoryId == directoryId);
            if (filter.Classification is { } classification) query = query.Where(c => c.Classification == classification);
            if (filter.Open is { } open) query = query.Where(c => (c.Classification != ChangeClassification.Approved) == open);
            if (filter.Search?.Trim() is { Length: > 0 } search)
            {
                var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
                query = query.Where(c => EF.Functions.ILike(c.Path, pattern, "\\"));
            }
            var page = await query.ToPageAsync(after, limit, token);
            return new Page<ChangeInfo>(await DescribeAsync(scope.Db, page.Items, token), page.NextCursor);
        }, ct);

    public Task<ChangeInfo> ApproveChangeAsync(Guid organizationId, Actor actor, Guid changeId, string reason, CancellationToken ct) =>
        DecideAsync(organizationId, actor, changeId, reason, ChangeClassification.Approved, "change.approved", async (db, change, token) =>
        {
            if (change.Classification == ChangeClassification.Approved) throw new ConflictException("The change is approved already.", "already_approved");
            // An older state is not the state of the file any more. Its approval would make the current one look wrong.
            if (await db.Set<FileChangeEvent>().AnyAsync(c => c.DirectoryId == change.DirectoryId && c.Path == change.Path
                    && (c.CreatedAt > change.CreatedAt || (c.CreatedAt == change.CreatedAt && c.Sequence > change.Sequence)), token))
                throw new ConflictException("The file changed again since. Look at the newest change.", "change_superseded");
            db.Add(new FileApproval
            {
                OrganizationId = organizationId, ChangeId = change.Id, DirectoryId = change.DirectoryId, Path = change.Path, Sha256 = change.NewSha256,
                Mode = change.NewMode, Owner = change.NewOwner, ApprovedBy = actor.UserId,
            });
        }, ct);

    public Task<ChangeInfo> ConfirmMaliciousAsync(Guid organizationId, Actor actor, Guid changeId, string reason, CancellationToken ct) =>
        DecideAsync(organizationId, actor, changeId, reason, ChangeClassification.ConfirmedMalicious, "change.confirmed_malicious", async (db, change, token) =>
        {
            if (change.Classification == ChangeClassification.ConfirmedMalicious) throw new ConflictException("The change is marked already.", "already_confirmed");
            if (await db.Set<FileApproval>().AnyAsync(a => a.ChangeId == change.Id, token))
                throw new ConflictException("Someone approved this change, so its state counts as expected. Approve a new baseline without the file first.", "already_approved");
        }, ct);

    private Task<ChangeInfo> DecideAsync(
        Guid organizationId, Actor actor, Guid changeId, string reason, ChangeClassification classification, string action,
        Func<ProtectZDbContext, FileChangeEvent, CancellationToken, Task> decide, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            var db = scope.Db;
            var agentId = await db.Set<FileChangeEvent>().Where(c => c.Id == changeId).Select(c => (Guid?)c.AgentId).SingleOrDefaultAsync(token)
                ?? throw new NotFoundException("No such change.");
            await LockAgentWorkAsync(db, agentId, token);
            var change = await db.Set<FileChangeEvent>().SingleAsync(c => c.Id == changeId, token);
            await decide(db, change, token);
            var before = EnumText.ToText(change.Classification);
            (change.Classification, change.DecidedBy, change.DecidedAt, change.DecisionNote) = (classification, actor.UserId, time.GetUtcNow(), reason.Trim());
            await db.SaveChangesAsync(token);
            // Neither path nor reason: entries cannot be erased, and both can hold personal data.
            scope.Audit(action, "file_change", changeId, new { from = before });
            return (await DescribeAsync(db, [change], token))[0];
        }, ct);

    /// <summary>The same lock as the processor's, so that a decision is not made while the state changes.</summary>
    private static Task<int> LockAgentWorkAsync(ProtectZDbContext db, Guid agentId, CancellationToken ct)
    {
        var key = $"integrity:{agentId}";
        return db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    private static async Task<MonitoredDirectory> FindDirectoryAsync(ProtectZDbContext db, Guid directoryId, CancellationToken ct) =>
        await db.Set<MonitoredDirectory>().SingleOrDefaultAsync(d => d.Id == directoryId, ct) ?? throw new NotFoundException("No such directory.");

    private async Task<IReadOnlyList<ChangeInfo>> DescribeAsync(ProtectZDbContext db, IReadOnlyList<FileChangeEvent> changes, CancellationToken ct)
    {
        var ids = changes.Select(c => c.DirectoryId).Distinct().ToList();
        var paths = await db.Set<MonitoredDirectory>().Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Path, ct);
        var names = await users.GetAsync([.. changes.Select(c => c.DecidedBy).OfType<Guid>().Distinct()], ct);
        return [.. changes.Select(c => new ChangeInfo(c, paths[c.DirectoryId], c.DecidedBy is { } id && names.TryGetValue(id, out var user) ? user.DisplayName : null))];
    }

    private async Task<string?> NameAsync(Guid userId, CancellationToken ct) =>
        (await users.GetAsync([userId], ct)).TryGetValue(userId, out var user) ? user.DisplayName : null;
}

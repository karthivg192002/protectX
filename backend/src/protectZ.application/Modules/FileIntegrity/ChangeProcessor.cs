using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.application.Modules.FileIntegrity;

/// <summary>
/// Turns stored events into the current state of files and into changes (spec 005). A message only says that there is work:
/// each run handles all waiting batches of the agent in the order in which they were stored, so messages may be late,
/// repeated or out of order. The batches, the changes and the inbox entry are saved together or not at all.
/// </summary>
public sealed class ChangeProcessor(TimeProvider time) : MessageHandler
{
    public const string Consumer = "integrity.changes";
    private const int MaxBatches = 20;

    public override async Task HandleAsync(Envelope message, ProtectZDbContext db, CancellationToken ct)
    {
        var agentId = message.Read<AgentEventsReceived>().AgentId;
        var key = $"integrity:{agentId}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var waiting = db.Set<AgentEventBatch>().Where(b => b.AgentId == agentId && b.ProcessedAt == null).OrderBy(b => b.CreatedAt).ThenBy(b => b.Id);
        var batches = await waiting.Take(MaxBatches + 1).ToListAsync(ct);
        var now = time.GetUtcNow();
        foreach (var batch in batches.Take(MaxBatches))
        {
            var events = JsonSerializer.Deserialize<List<AgentEvent>>(batch.Events, JsonSerializerOptions.Web)!;
            // A directory at a time: events of different directories do not influence each other.
            foreach (var group in events.GroupBy(e => e.DirectoryId))
            {
                var directory = await db.Set<MonitoredDirectory>().SingleAsync(d => d.Id == group.Key, ct);
                await new DirectoryRun(db, directory, message, now).HandleAsync([.. group], ct);
            }
            (batch.ProcessedAt, batch.Events) = (now, "[]"); // The changes hold what matters; paths are not kept twice.
            await db.SaveChangesAsync(ct);
        }
        // The rest gets a transaction of its own.
        if (batches.Count > MaxBatches)
            db.AddMessage(message.OrganizationId, message.CorrelationId, new AgentEventsReceived(agentId, batches[^1].FirstSequence, batches[^1].LastSequence), message.MessageId);
    }

    private sealed class DirectoryRun(ProtectZDbContext db, MonitoredDirectory directory, Envelope message, DateTimeOffset now)
    {
        private readonly Dictionary<string, FileState?> _expected = new(StringComparer.Ordinal);
        private Dictionary<string, MonitoredFile> _files = [];
        private IntegrityBaseline? _baseline;
        private int _unexpected, _suspicious;

        public async Task HandleAsync(IReadOnlyList<AgentEvent> events, CancellationToken ct)
        {
            _baseline = await db.Set<IntegrityBaseline>().SingleOrDefaultAsync(b => b.DirectoryId == directory.Id && b.Status == BaselineStatus.Trusted, ct);
            var paths = events.Where(e => e.Path is not null).Select(e => e.Path!).Distinct().ToList();
            _files = await db.Set<MonitoredFile>().Where(f => f.DirectoryId == directory.Id && paths.Contains(f.Path)).ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, ct);
            await LoadExpectedAsync(paths, ct);

            foreach (var e in events)
            {
                switch (e.Type)
                {
                    case AgentEventType.File: Seen(e); break;
                    case AgentEventType.Deleted: Gone(e, e.Path!); break;
                    case AgentEventType.ScanCompleted: await CompleteScanAsync(e, ct); break;
                    case AgentEventType.ScanStarted: break;
                }
            }
            await db.SaveChangesAsync(ct);
            if (_unexpected + _suspicious > 0)
            {
                db.AddMessage(directory.OrganizationId, message.CorrelationId,
                    new ChangesDetected(Guid.CreateVersion7(), directory.AgentId, directory.Id, _unexpected, _suspicious), message.MessageId);
                await db.SaveChangesAsync(ct);
            }
        }

        private void Seen(AgentEvent e)
        {
            var after = new FileState(Convert.FromHexString(e.Sha256!), e.Mode, e.Owner);
            if (_files.TryGetValue(e.Path!, out var file))
            {
                var before = State(file);
                if (e.ScanId is not null) file.LastScanId = e.ScanId;
                if (before.Same(after)) return; // Already known, for example from the watcher.
                var type = before.Sha256.AsSpan().SequenceEqual(after.Sha256) ? FileChangeType.Metadata : FileChangeType.Modified;
                Record(e, e.Path!, type, file, after, e.Size);
                (file.Sha256, file.Size, file.Mode, file.Owner) = (after.Sha256, e.Size!.Value, e.Mode, e.Owner);
                return;
            }
            Record(e, e.Path!, FileChangeType.Created, null, after, e.Size);
            _files[e.Path!] = file = new MonitoredFile
            {
                OrganizationId = directory.OrganizationId, DirectoryId = directory.Id, Path = e.Path!, Sha256 = after.Sha256, Size = e.Size!.Value,
                Mode = e.Mode, Owner = e.Owner, LastScanId = e.ScanId,
            };
            db.Add(file);
        }

        private void Gone(AgentEvent e, string path)
        {
            if (!_files.Remove(path, out var file)) return;
            Record(e, path, FileChangeType.Deleted, file, null, null);
            db.Remove(file);
        }

        /// <summary>What was not seen in a full comparison is gone. This is how a deletion is found that the watcher missed.</summary>
        private async Task CompleteScanAsync(AgentEvent e, CancellationToken ct)
        {
            await db.SaveChangesAsync(ct);
            var missing = await db.Set<MonitoredFile>().Where(f => f.DirectoryId == directory.Id && f.LastScanId != e.ScanId).ToListAsync(ct);
            await LoadExpectedAsync([.. missing.Select(f => f.Path)], ct);
            foreach (var file in missing)
            {
                // Left out since the last comparison. That is recorded as a change of the settings, not of the file.
                if (PathPattern.MatchesAny(directory.Exclude, file.Path))
                {
                    db.Remove(file);
                    continue;
                }
                _files[file.Path] = file;
                Gone(e, file.Path);
            }
            directory.FirstScanAt ??= now;
            directory.LastScanAt = now;
            // The heartbeat says so too, but later.
            if (directory.Status == DirectoryStatus.Pending) directory.Status = DirectoryStatus.Monitoring;
        }

        private void Record(AgentEvent e, string path, FileChangeType type, MonitoredFile? old, FileState? after, long? size)
        {
            // The first comparison only collects: nothing has changed yet.
            if (directory.FirstScanAt is null) return;
            var before = old is null ? null : State(old);
            var (classification, reason) = ChangeClassifier.Classify(_baseline is not null, _expected.GetValueOrDefault(path), before, after, path);
            var changing = PathPattern.MatchesAny(directory.Changing, path);
            db.Add(new FileChangeEvent
            {
                OrganizationId = directory.OrganizationId, AgentId = directory.AgentId, DirectoryId = directory.Id, Sequence = e.Sequence, Path = path,
                ChangeType = type, Classification = classification, Reason = reason, ChangingPath = changing, OccurredAt = e.OccurredAt,
                OldSha256 = before?.Sha256, NewSha256 = after?.Sha256, OldSize = old?.Size, NewSize = size,
                OldMode = before?.Mode, NewMode = after?.Mode, OldOwner = before?.Owner, NewOwner = after?.Owner,
            });
            if (classification == ChangeClassification.Suspicious) _suspicious++;
            else if (classification == ChangeClassification.Unexpected && !changing && _baseline is not null) _unexpected++;
        }

        /// <summary>The newest approval of each file since the baseline, otherwise the baseline.</summary>
        private async Task LoadExpectedAsync(List<string> paths, CancellationToken ct)
        {
            if (_baseline is null || paths.Count == 0) return;
            foreach (var chunk in paths.Chunk(1000))
            {
                foreach (var f in await db.Set<IntegrityBaselineFile>().Where(f => f.BaselineId == _baseline.Id && chunk.Contains(f.Path)).ToListAsync(ct))
                    _expected[f.Path] = new FileState(f.Sha256, f.Mode, f.Owner);
                var approvals = await db.Set<FileApproval>()
                    .Where(a => a.DirectoryId == directory.Id && a.CreatedAt > _baseline.CreatedAt && chunk.Contains(a.Path)).OrderBy(a => a.CreatedAt).ToListAsync(ct);
                foreach (var a in approvals) _expected[a.Path] = a.Sha256 is null ? null : new FileState(a.Sha256, a.Mode, a.Owner);
            }
        }

        private static FileState State(MonitoredFile file) => new(file.Sha256, file.Mode, file.Owner);
    }
}

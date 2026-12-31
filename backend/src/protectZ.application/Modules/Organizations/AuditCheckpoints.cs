using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations;

public sealed class AuditCheckpointOptions
{
    /// <summary>
    /// Folder outside the database for the last hash of every audit log. Use storage that the database administrators
    /// cannot change, such as a write-once mount. Empty: no checkpoints.
    /// </summary>
    public string? CheckpointDirectory { get; set; }
    public TimeSpan CheckpointInterval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>Position and hash of an entry of one organization's audit log, as it was at the time.</summary>
public sealed record AuditCheckpoint(DateTimeOffset At, Guid OrganizationId, long Sequence, string Hash);

/// <summary>
/// Notes the last hash of every audit log in files, and checks that the entries noted earlier are still there. The hash
/// chain alone cannot show that entries were cut off at the end, or that someone wrote the whole chain anew (T09).
/// Files hold IDs and hashes only, one JSON object per line, and are only ever appended to.
/// </summary>
public sealed partial class AuditCheckpoints(
    IServiceScopeFactory scopes, IOptions<AuditCheckpointOptions> options, TimeProvider time, ILogger<AuditCheckpoints> logger) : BackgroundService
{
    private sealed record Head(Guid OrganizationId, long Sequence, string Hash);

    /// <returns>Organizations whose log no longer contains the entry that was noted last.</returns>
    public async Task<IReadOnlyList<Guid>> RunOnceAsync(CancellationToken ct)
    {
        var directory = options.Value.CheckpointDirectory;
        if (string.IsNullOrEmpty(directory)) return [];
        Directory.CreateDirectory(directory);
        var known = await ReadAsync(directory, ct);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpsDbContext>();
        var broken = new List<Guid>();
        foreach (var checkpoints in known.Values.Chunk(500))
        {
            var ids = checkpoints.Select(c => c.OrganizationId).ToArray();
            var sequences = checkpoints.Select(c => c.Sequence).ToArray();
            var found = await db.Database.SqlQuery<Head>(
                $"SELECT organization_id, sequence, hash FROM public.audit_log_hashes_at({ids}, {sequences})").ToDictionaryAsync(h => h.OrganizationId, ct);
            foreach (var checkpoint in checkpoints)
            {
                if (found.TryGetValue(checkpoint.OrganizationId, out var now) && now.Hash == checkpoint.Hash) continue;
                broken.Add(checkpoint.OrganizationId);
                LogBroken(checkpoint.OrganizationId, checkpoint.Sequence, checkpoint.At);
            }
        }

        var heads = new List<Head>();
        foreach (var ids in (await db.Set<Organization>().IgnoreQueryFilters().Select(o => o.Id).ToListAsync(ct)).Chunk(500))
            heads.AddRange(await db.Database.SqlQuery<Head>($"SELECT organization_id, sequence, hash FROM public.audit_log_heads({ids})").ToListAsync(ct));
        var at = time.GetUtcNow();
        // A broken log gets no new checkpoint, so that it is reported until someone has dealt with it.
        var lines = heads.Where(h => !broken.Contains(h.OrganizationId) && !(known.TryGetValue(h.OrganizationId, out var k) && k.Sequence >= h.Sequence))
            .Select(h => JsonSerializer.Serialize(new AuditCheckpoint(at, h.OrganizationId, h.Sequence, h.Hash), JsonSerializerOptions.Web)).ToList();
        // One file per computer and month, so that instances do not write to the same one.
        var file = $"audit-{Environment.MachineName.ToLowerInvariant()}-{at.ToString("yyyyMM", CultureInfo.InvariantCulture)}.jsonl";
        if (lines.Count > 0) await File.AppendAllLinesAsync(Path.Combine(directory, file), lines, ct);
        return broken;
    }

    /// <summary>The highest position noted for each organization.</summary>
    private async Task<Dictionary<Guid, AuditCheckpoint>> ReadAsync(string directory, CancellationToken ct)
    {
        var known = new Dictionary<Guid, AuditCheckpoint>();
        foreach (var file in Directory.EnumerateFiles(directory, "audit-*.jsonl"))
        {
            await foreach (var line in File.ReadLinesAsync(file, ct))
            {
                AuditCheckpoint? checkpoint;
                try { checkpoint = JsonSerializer.Deserialize<AuditCheckpoint>(line, JsonSerializerOptions.Web); }
                catch (JsonException) { checkpoint = null; } // Such as a line that was cut off by a crash.
                if (checkpoint is null) LogUnreadable(file);
                else if (!known.TryGetValue(checkpoint.OrganizationId, out var other) || other.Sequence < checkpoint.Sequence)
                    known[checkpoint.OrganizationId] = checkpoint;
            }
        }
        return known;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        if (string.IsNullOrEmpty(options.Value.CheckpointDirectory))
        {
            LogOff();
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested) { LogFailed(e); }
            catch (Exception) { return; }
            await Task.Delay(options.Value.CheckpointInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // Operations must be alerted on this event.
    [LoggerMessage(EventName = "AuditLogTruncated", Level = LogLevel.Critical, Message = "The audit log of organization {OrganizationId} no longer has entry {Sequence} as it was noted at {At}: entries were removed or rewritten")]
    private partial void LogBroken(Guid organizationId, long sequence, DateTimeOffset at);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit checkpoint file {File} has a line that cannot be read")]
    private partial void LogUnreadable(string file);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Audit:CheckpointDirectory is not set: entries removed from the end of an audit log would not be noticed")]
    private partial void LogOff();

    [LoggerMessage(Level = LogLevel.Error, Message = "Audit checkpoints could not be written or checked")]
    private partial void LogFailed(Exception exception);
}

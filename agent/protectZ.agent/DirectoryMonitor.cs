using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.agent;

/// <summary>
/// Watches one directory. The watcher only names paths that may have changed; what counts is what is read from the disk
/// and compared with the state that was reported last. A comparison of everything finds what the watcher missed.
/// Its methods run one after the other, on the loop of <see cref="AgentWorker"/>.
/// </summary>
public sealed partial class DirectoryMonitor : IDisposable
{
    /// <summary>The limit of protectZ for a path.</summary>
    private const int MaxPathBytes = 2000;
    private const int BatchSize = 200;

    private readonly DirectorySettings _settings;
    private readonly EventBacklog _queue;
    private readonly TimeSpan _quiet;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, long> _touched = new(StringComparer.Ordinal);
    private FileSystemWatcher? _watcher;
    private volatile bool _missedEvents;
    private DateTimeOffset _retryAt;

    public DirectoryMonitor(DirectorySettings settings, IReadOnlyList<string> allowedRoots, EventBacklog queue, Dictionary<string, FileFacts>? state, TimeSpan quiet, ILogger logger)
    {
        (_settings, _queue, _quiet, _logger) = (settings, queue, quiet, logger);
        State = state ?? new(StringComparer.Ordinal);
        // Without a state it is not known what protectZ knows, so everything is reported.
        NeedsFullReport = state is null;
        if (!IsAllowed(settings.Path, allowedRoots))
            (Status, Detail) = ("refused", "Not in the list of allowed folders on the server (allowedRoots in agent.json).");
        else Watch();
    }

    public Guid Id => _settings.Id;
    public DirectorySettings Settings => _settings;

    /// <summary>What was reported last, by path.</summary>
    public Dictionary<string, FileFacts> State { get; }
    public bool NeedsFullReport { get; set; }
    public string Status { get; private set; } = "pending";
    public string? Detail { get; private set; }
    public DateTimeOffset? ComparedAt { get; private set; }
    public int SkippedFiles { get; private set; }

    /// <summary>A folder or something below it, after links were resolved: a link in an allowed folder must not lead out of it.</summary>
    public static bool IsAllowed(string path, IReadOnlyList<string> allowedRoots)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var real = Resolve(path) + Path.DirectorySeparatorChar;
        return allowedRoots.Any(root => real.StartsWith(Path.TrimEndingDirectorySeparator(Resolve(root)) + Path.DirectorySeparatorChar, comparison));
    }

    private static string Resolve(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var resolved = Path.GetPathRoot(full)!;
        foreach (var part in full[resolved.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            resolved = Path.Combine(resolved, part);
            try { if (new DirectoryInfo(resolved).ResolveLinkTarget(returnFinalTarget: true) is { } target) resolved = target.FullName; }
            catch (IOException) { /* Does not exist, or a circle of links: compared as it is written. */ }
        }
        return Path.TrimEndingDirectorySeparator(resolved);
    }

    private void Watch()
    {
        _watcher?.Dispose();
        _watcher = null;
        if (!Directory.Exists(_settings.Path))
        {
            (Status, Detail) = ("error", "The directory does not exist.");
            return;
        }
        try
        {
            _watcher = new FileSystemWatcher(_settings.Path)
            {
                IncludeSubdirectories = true, InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes | NotifyFilters.Security,
            };
            _watcher.Created += (_, e) => Touch(e.FullPath);
            _watcher.Changed += (_, e) => Touch(e.FullPath);
            _watcher.Deleted += (_, e) => Touch(e.FullPath);
            _watcher.Renamed += (_, e) => { Touch(e.OldFullPath); Touch(e.FullPath); };
            // More happened than the buffer holds.
            _watcher.Error += (_, e) => { LogOverflow(e.GetException(), _settings.Path); _missedEvents = true; };
            _watcher.EnableRaisingEvents = true;
            (Status, Detail) = ("monitoring", null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Such as too few inotify watches. The regular comparison still works.
            (Status, Detail) = ("error", $"Cannot watch the directory: {e.GetType().Name}. It is compared at intervals only.");
        }
    }

    private void Touch(string path) => _touched[path] = Environment.TickCount64;

    /// <summary>Reads the paths that have been quiet for a moment.</summary>
    /// <returns>False if the queue is full.</returns>
    public async Task<bool> HandleTouchedAsync(CancellationToken ct)
    {
        if (Status == "refused") return true;
        if (_missedEvents)
        {
            _missedEvents = false;
            return await CompareAsync(false, ct);
        }
        var limit = Environment.TickCount64 - (long)_quiet.TotalMilliseconds;
        var ready = _touched.Where(t => t.Value <= limit).Select(t => t.Key).ToList();
        if (ready.Count == 0) return true;
        var batch = new List<(string Path, FileFacts? Facts, FileEvent Event)>();
        foreach (var path in ready)
        {
            _touched.TryRemove(path, out _);
            var relative = Relative(path);
            if (relative is null) { _missedEvents |= !Directory.Exists(_settings.Path); continue; }
            if (new DirectoryInfo(path) is { Exists: true, LinkTarget: null })
            {
                // A folder that was moved here reports itself but not its files.
                foreach (var file in Files(path)) await LookAsync(file, batch, ct);
            }
            else
            {
                await LookAsync(path, batch, ct);
                // A folder that was moved away or deleted.
                foreach (var gone in State.Keys.Where(k => k.StartsWith(relative + "/", StringComparison.Ordinal)).ToList())
                    if (!Exists(gone)) batch.Add((gone, null, Event("deleted", gone, null, null)));
            }
            if (batch.Count >= BatchSize && !Store(batch)) return false;
        }
        return Store(batch);
    }

    /// <summary>Reads every file.</summary>
    /// <param name="report">True: reports everything, so that protectZ can correct what it knows. False: only the differences.</param>
    /// <returns>False if the queue is full. Then it must be done again later.</returns>
    public async Task<bool> CompareAsync(bool report, CancellationToken ct)
    {
        if (Status == "refused" || DateTimeOffset.UtcNow < _retryAt) return true;
        // The folder may have come back, or the watcher may have failed.
        if (Status != "monitoring" || !Directory.Exists(_settings.Path)) Watch();
        // A folder that is missing as a whole is an error to report, not a thousand deleted files: it may just not be mounted.
        if (!Directory.Exists(_settings.Path))
        {
            _retryAt = DateTimeOffset.UtcNow.AddMinutes(1);
            return true;
        }

        SkippedFiles = 0;
        Guid? scan = report ? Guid.CreateVersion7() : null;
        var batch = new List<(string Path, FileFacts? Facts, FileEvent Event)>();
        if (report && !_queue.Add([Event("scan_started", null, null, scan)])) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Files(_settings.Path))
        {
            ct.ThrowIfCancellationRequested();
            if (Relative(file) is { } relative) seen.Add(relative);
            await LookAsync(file, batch, ct, scan);
            if (batch.Count >= BatchSize && !Store(batch)) return false;
        }
        foreach (var gone in State.Keys.Where(k => !seen.Contains(k)).ToList())
            if (IsExcluded(gone)) State.Remove(gone);
            else if (!Exists(gone)) batch.Add((gone, null, Event("deleted", gone, null, null)));
        if (!Store(batch)) return false;
        if (report && !_queue.Add([Event("scan_completed", null, null, scan)])) return false;
        if (report) NeedsFullReport = false;
        ComparedAt = DateTimeOffset.UtcNow;
        return true;
    }

    private async Task LookAsync(string path, List<(string, FileFacts?, FileEvent)> batch, CancellationToken ct, Guid? scan = null)
    {
        if (Relative(path) is not { } relative || IsExcluded(relative)) return;
        if (Encoding.UTF8.GetByteCount(relative) > MaxPathBytes) { SkippedFiles++; return; }
        FileFacts? facts;
        try { facts = await FileFacts.ReadAsync(path, ct); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SkippedFiles++;
            // During a full report the file must not look deleted because it could not be read.
            if (scan is null || !State.TryGetValue(relative, out facts)) return;
        }
        var known = State.GetValueOrDefault(relative);
        if (facts == known && scan is null) return;
        if (facts is not null) batch.Add((relative, facts, Event("file", relative, facts, scan)));
        else if (known is not null) batch.Add((relative, null, Event("deleted", relative, null, null)));
    }

    /// <summary>The state changes only with what the queue has taken, so a crash or a full queue causes a repetition and no loss.</summary>
    private bool Store(List<(string Path, FileFacts? Facts, FileEvent Event)> batch)
    {
        if (!_queue.Add([.. batch.Select(b => b.Event)])) return false;
        foreach (var (path, facts, _) in batch)
        {
            if (facts is null) State.Remove(path);
            else State[path] = facts;
        }
        batch.Clear();
        return true;
    }

    private FileEvent Event(string type, string? path, FileFacts? facts, Guid? scan) =>
        new(0, _settings.Id, type, path, facts?.Sha256, facts?.Size, facts?.Mode, facts?.Owner, scan, DateTimeOffset.UtcNow);

    /// <summary>All files and links below a folder. Links are listed and not followed, so there are no circles.</summary>
    private static IEnumerable<string> Files(string directory)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };
        var waiting = new Stack<string>([directory]);
        while (waiting.TryPop(out var current))
        {
            foreach (var entry in new DirectoryInfo(current).EnumerateFileSystemInfos("*", options))
            {
                if (entry is DirectoryInfo && entry.LinkTarget is null) waiting.Push(entry.FullName);
                else if (entry.LinkTarget is not null || (entry.Attributes & FileAttributes.Device) == 0) yield return entry.FullName;
            }
        }
    }

    private bool IsExcluded(string relative) => PathPattern.MatchesAny(_settings.Exclude, relative);

    private bool Exists(string relative)
    {
        var info = new FileInfo(Path.Combine(_settings.Path, relative));
        return info.Exists || info.LinkTarget is not null;
    }

    private string? Relative(string path)
    {
        var relative = Path.GetRelativePath(_settings.Path, path).Replace(Path.DirectorySeparatorChar, '/');
        return relative is "." || relative.StartsWith("../", StringComparison.Ordinal) || relative == ".." ? null : relative;
    }

    public void Dispose() => _watcher?.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The watcher of {Directory} missed changes; everything is compared")]
    private partial void LogOverflow(Exception exception, string directory);
}

using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace protectZ.agent;

/// <summary>
/// Three loops: watching files, sending events, and the heartbeat, which also brings new settings. Without a connection
/// watching goes on and events wait in the queue.
/// </summary>
public sealed partial class AgentWorker(AgentOptions options, ProtectZClient client, EventBacklog queue, ILogger<AgentWorker> logger, IHostApplicationLifetime? lifetime = null)
    : BackgroundService
{
    // The limits of protectZ are 500 events and 1 MB.
    private const int EventsPerRequest = 500;
    private const int BytesPerRequest = 900_000;
    private static readonly TimeSpan MaxPause = TimeSpan.FromMinutes(5);

    private readonly string _statePath = Path.Combine(options.DataDirectory, "state");
    private readonly SemaphoreSlim _settingsChanged = new(0, 1);
    private readonly SemaphoreSlim _eventsWaiting = new(0, 1);
    private volatile List<DirectoryMonitor> _monitors = [];
    private Settings? _settings;
    private Guid? _resyncWanted, _resyncDone;

    public static string Version { get; } = typeof(AgentWorker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>Of the agent's own program, so that protectZ notices if it is exchanged.</summary>
    public static string? BinarySha256 { get; } = HashOwnProgram();

    private static string? HashOwnProgram()
    {
        try
        {
            var library = Path.Combine(AppContext.BaseDirectory, "protectZ.agent.dll");
            using var file = File.OpenRead(File.Exists(library) ? library : Environment.ProcessPath!);
            return Convert.ToHexStringLower(SHA256.HashData(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        Task[] loops = [WatchAsync(stop.Token), SendAsync(stop.Token), HeartbeatAsync(stop.Token)];
        try { await await Task.WhenAny(loops); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (AgentRefusedException e)
        {
            // Without the right to report there is nothing to do. An administrator enrols the agent again.
            LogRefused(e);
            Environment.ExitCode = 2;
        }
        catch (Exception e)
        {
            // A fault in the agent. It stops with an error, so that systemd or Windows starts it again.
            LogFailed(e);
            Environment.ExitCode = 1;
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(loops).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            foreach (var monitor in _monitors) monitor.Dispose();
            lifetime?.StopApplication();
        }
    }

    // --- Watching

    private async Task WatchAsync(CancellationToken ct)
    {
        var state = LoadState();
        _settings = state.Settings;
        if (_settings is not null) Apply(_settings, state.Files);
        var nextCompare = DateTimeOffset.MinValue; // At the start, for what happened while the agent was not running.
        var nextSave = DateTimeOffset.UtcNow.AddMinutes(5);
        try
        {
            while (true)
            {
                if (await _settingsChanged.WaitAsync(TimeSpan.FromMilliseconds(250), ct) && _settings is { } changed)
                    Apply(changed, _monitors.ToDictionary(m => m.Id, m => m.State));

                var resync = _resyncWanted;
                var all = queue.Overflowed || (resync is not null && resync != _resyncDone);
                var compare = DateTimeOffset.UtcNow >= nextCompare;
                var complete = true;
                foreach (var monitor in _monitors)
                {
                    if (all || compare || monitor.NeedsFullReport) complete &= await monitor.CompareAsync(all || monitor.NeedsFullReport, ct);
                    else complete &= await monitor.HandleTouchedAsync(ct);
                    if (queue.Count > 0) Signal(_eventsWaiting);
                }
                if (!complete)
                {
                    // The queue is full. It empties when there is a connection; then everything is compared.
                    LogFull(queue.Count);
                    while (queue.Count > options.MaxQueuedEvents / 2) await Task.Delay(TimeSpan.FromSeconds(1), ct);
                    // The settings are kept, but what was reported is not certain any more.
                    foreach (var monitor in _monitors) monitor.NeedsFullReport = true;
                    queue.ClearOverflow();
                    continue;
                }
                if (all)
                {
                    queue.ClearOverflow();
                    _resyncDone = resync;
                }
                if (compare && _monitors.Count > 0) nextCompare = DateTimeOffset.UtcNow + options.CompareInterval;
                if (all || compare || DateTimeOffset.UtcNow >= nextSave)
                {
                    SaveState();
                    nextSave = DateTimeOffset.UtcNow.AddMinutes(5);
                }
            }
        }
        finally { SaveState(); }
    }

    /// <summary>Keeps the state of directories that stay. New ones, and those whose patterns changed, are reported as a whole.</summary>
    private void Apply(Settings settings, Dictionary<Guid, Dictionary<string, FileFacts>> states)
    {
        var old = _monitors.ToDictionary(m => m.Id);
        var next = new List<DirectoryMonitor>();
        foreach (var directory in settings.Directories)
        {
            if (old.TryGetValue(directory.Id, out var same) && same.Settings.Path == directory.Path && same.Settings.Exclude.SequenceEqual(directory.Exclude))
            {
                next.Add(same);
                old.Remove(directory.Id);
                continue;
            }
            var monitor = new DirectoryMonitor(directory, options.AllowedRoots, queue, states.GetValueOrDefault(directory.Id), options.Quiet, logger);
            monitor.NeedsFullReport |= old.ContainsKey(directory.Id);
            next.Add(monitor);
        }
        foreach (var gone in old.Values) gone.Dispose();
        _monitors = next;
    }

    // --- Sending

    private async Task SendAsync(CancellationToken ct)
    {
        var pause = TimeSpan.Zero;
        while (true)
        {
            var events = queue.Peek(EventsPerRequest, BytesPerRequest);
            if (events.Count == 0)
            {
                await _eventsWaiting.WaitAsync(TimeSpan.FromSeconds(5), ct);
                continue;
            }
            try
            {
                var accepted = await client.SendAsync(events, ct);
                queue.Confirm(accepted.AcceptedThrough);
                Follow(accepted.Instructions);
                pause = TimeSpan.Zero;
            }
            catch (Exception e) when (IsTemporary(e, ct))
            {
                pause = Longer(pause);
                LogNotSent(e.Message, queue.Count, pause.TotalSeconds);
                await Task.Delay(pause, ct);
            }
        }
    }

    // --- Heartbeat

    private async Task HeartbeatAsync(CancellationToken ct)
    {
        while (true)
        {
            try
            {
                if (client.Identity.NotAfter - DateTimeOffset.UtcNow < DeviceIdentity.RenewBefore)
                    await client.RenewAsync(DateTimeOffset.UtcNow, next => next.Save(options.DataDirectory), ct);
                var monitors = _monitors;
                var answer = await client.HeartbeatAsync(new HeartbeatReport(Version, BinarySha256, queue.Count, monitors.Sum(m => m.SkippedFiles), _resyncDone,
                    [.. monitors.Select(m => new DirectoryReport(m.Id, m.Status, m.Detail, m.ComparedAt))]), ct);
                Follow(answer);
                if (_settings is null || _settings.Version != answer.ConfigVersion)
                {
                    _settings = await client.SettingsAsync(ct);
                    Signal(_settingsChanged);
                }
            }
            catch (Exception e) when (IsTemporary(e, ct)) { LogNoHeartbeat(e.Message); }
            await Task.Delay(options.HeartbeatInterval, ct);
        }
    }

    private void Follow(Instructions instructions) => _resyncWanted = instructions.ResyncId;

    private static bool IsTemporary(Exception e, CancellationToken ct) =>
        !ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or JsonException or IOException;

    /// <summary>Longer with every failure, and not the same for all agents, so that they do not all come back at once.</summary>
    private static TimeSpan Longer(TimeSpan pause) =>
        pause == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(Math.Min(pause.TotalSeconds * (1.5 + Random.Shared.NextDouble()), MaxPause.TotalSeconds));

    private static void Signal(SemaphoreSlim semaphore)
    {
        try { if (semaphore.CurrentCount == 0) semaphore.Release(); }
        catch (SemaphoreFullException) { /* Someone else signalled at the same moment. */ }
    }

    // --- State

    private sealed record SavedState(Settings? Settings, Dictionary<Guid, Dictionary<string, FileFacts>> Files);

    private SavedState LoadState()
    {
        try
        {
            if (SecretFiles.Read(_statePath) is { } data && JsonSerializer.Deserialize<SavedState>(data) is { } state) return state;
        }
        catch (Exception e) when (e is JsonException or CryptographicException or IOException) { LogStateLost(e); }
        return new(null, []); // Everything is reported again; protectZ ignores what it knows.
    }

    private void SaveState()
    {
        try
        {
            SecretFiles.Write(_statePath, JsonSerializer.SerializeToUtf8Bytes(new SavedState(_settings,
                _monitors.Where(m => !m.NeedsFullReport).ToDictionary(m => m.Id, m => m.State))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LogStateNotSaved(e); }
    }

    public override void Dispose()
    {
        _settingsChanged.Dispose();
        _eventsWaiting.Dispose();
        base.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "protectZ refuses this agent. Enrol it again with a new token")]
    private partial void LogRefused(Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "The agent failed and stops")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Events were not sent: {Reason}. {Waiting} wait. Next attempt in {Seconds:F0} s")]
    private partial void LogNotSent(string reason, int waiting, double seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No heartbeat: {Reason}")]
    private partial void LogNoHeartbeat(string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "The queue is full with {Waiting} events; everything is compared once there is room")]
    private partial void LogFull(int waiting);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved state cannot be read; everything is reported again")]
    private partial void LogStateLost(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The state could not be saved")]
    private partial void LogStateNotSaved(Exception exception);
}

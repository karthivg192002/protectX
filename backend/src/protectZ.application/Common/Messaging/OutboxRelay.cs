using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Messaging;

namespace protectZ.application.Common.Messaging;

public sealed class MessagingOptions
{
    /// <summary>How often the outbox is read when it was empty.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Waiting time before each new attempt. Null: 10 seconds, 1 minute, 10 minutes. After the last one a message goes to the dead letter queue.</summary>
    public IReadOnlyList<TimeSpan>? RetryDelays { get; set; }

    internal IReadOnlyList<TimeSpan> Delays => RetryDelays ?? [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)];
}

/// <summary>Moves messages from the outbox to the message transport.</summary>
public interface IOutboxRelay
{
    /// <summary>
    /// Publishes the oldest waiting messages. If the process stops between publishing and marking, they are published
    /// again; the inbox of the consumers handles that. Several relays can run at once.
    /// </summary>
    /// <returns>How many were published.</returns>
    Task<int> PublishPendingAsync(CancellationToken ct);

    /// <summary>Deletes what is no longer needed. Unpublished messages stay, however old they are.</summary>
    Task PurgeAsync(CancellationToken ct);
}

public sealed partial class OutboxRelay(
    IServiceScopeFactory scopes, IMessageTransport transport, IOptions<MessagingOptions> options, TimeProvider time, ILogger<OutboxRelay> logger)
    : BackgroundService, IOutboxRelay
{
    private const int BatchSize = 100;
    private const int MaxFailures = 3;
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PublishedRetention = TimeSpan.FromDays(7);
    // Much longer than a message can still arrive twice.
    private static readonly TimeSpan InboxRetention = TimeSpan.FromDays(30);

    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpsDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var waiting = await db.Set<OutboxMessage>().FromSql($"""
            SELECT * FROM public.outbox_messages WHERE published_at IS NULL ORDER BY id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            """).AsNoTracking().ToListAsync(ct);

        var published = new List<Guid>();
        var failures = new List<Exception>();
        foreach (var message in waiting)
        {
            try
            {
                await transport.PublishAsync(message.Id, message.MessageType, Encoding.UTF8.GetBytes(message.Payload), ct);
                published.Add(message.Id);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // One message that cannot be sent must not hold up the others. Several failures mean the broker is away.
                failures.Add(e);
                if (failures.Count == MaxFailures) break;
            }
        }
        if (published.Count > 0)
        {
            var now = time.GetUtcNow();
            await db.Set<OutboxMessage>().Where(m => published.Contains(m.Id)).ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishedAt, now), ct);
        }
        await transaction.CommitAsync(ct);
        return failures.Count == 0 ? published.Count : throw new AggregateException($"{failures.Count} messages could not be published.", failures);
    }

    public async Task PurgeAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpsDbContext>();
        var (outbox, inbox) = (time.GetUtcNow() - PublishedRetention, time.GetUtcNow() - InboxRetention);
        await db.Set<OutboxMessage>().Where(m => m.PublishedAt < outbox).ExecuteDeleteAsync(ct);
        await db.Set<InboxMessage>().Where(m => m.ProcessedAt < inbox).ExecuteDeleteAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The rest runs in the background, so that a slow database does not delay the start.
        await Task.Yield();
        var backoff = TimeSpan.Zero;
        var nextPurge = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var full = await PublishPendingAsync(stoppingToken) == BatchSize;
                backoff = TimeSpan.Zero;
                if (time.GetUtcNow() >= nextPurge)
                {
                    await PurgeAsync(stoppingToken);
                    nextPurge = time.GetUtcNow().AddHours(1);
                }
                if (!full) await Task.Delay(options.Value.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception e)
            {
                backoff = backoff == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
                LogFailed(e, backoff.TotalSeconds);
                await Task.Delay(backoff, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The outbox could not be published completely; the rest stays there. Next attempt in {Seconds} s")]
    private partial void LogFailed(Exception exception, double seconds);
}

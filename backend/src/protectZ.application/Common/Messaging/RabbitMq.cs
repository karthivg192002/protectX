using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace protectZ.application.Common.Messaging;

/// <summary>Address of the broker, such as amqps://user:password@host/vhost.</summary>
public sealed record RabbitMqAddress(Uri Uri);

/// <summary>
/// Exchange and queues. Each consumer has a queue with its name, one queue per waiting time in which failed messages wait,
/// and a dead letter queue. All are quorum queues, and messages move between them without being lost if a node stops.
/// </summary>
internal static class RabbitMqTopology
{
    public const string Exchange = "sm.events";
    // A message that keeps crashing the process never reaches the retry logic. The broker stops it after this many deliveries.
    private const int DeliveryLimit = 20;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static string DeadLetterQueue(string consumer) => $"{consumer}.dlq";

    // The time is part of the name, because the arguments of an existing queue cannot be changed.
    public static string RetryQueue(string consumer, TimeSpan delay) =>
        string.Create(CultureInfo.InvariantCulture, $"{consumer}.retry.{(long)delay.TotalMilliseconds}");

    public static async Task<IConnection> ConnectAsync(RabbitMqAddress address, string name, CancellationToken ct) =>
        // Recovery is ours: a new connection also declares the queues again and leaves no half-finished deliveries.
        await new ConnectionFactory { Uri = address.Uri, AutomaticRecoveryEnabled = false, ClientProvidedName = $"protectz-{name}", RequestedConnectionTimeout = Timeout }
            .CreateConnectionAsync(ct);

    /// <summary>A channel on which publishing completes only after the broker has confirmed that the message is stored.</summary>
    public static Task<IChannel> OpenChannelAsync(IConnection connection, ushort concurrency, CancellationToken ct) =>
        connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true, consumerDispatchConcurrency: concurrency), ct);

    public static async Task DeclareAsync(IChannel channel, IEnumerable<Subscription> subscriptions, IReadOnlyList<TimeSpan> delays, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        foreach (var subscription in subscriptions)
        {
            var consumer = subscription.Consumer;
            await QueueAsync(DeadLetterQueue(consumer), []);
            await QueueAsync(consumer, MovesTo(DeadLetterQueue(consumer), new() { ["x-delivery-limit"] = DeliveryLimit }));
            foreach (var delay in delays.Distinct())
                await QueueAsync(RetryQueue(consumer, delay), MovesTo(consumer, new() { ["x-message-ttl"] = (long)delay.TotalMilliseconds }));
            foreach (var type in subscription.MessageTypes)
                await channel.QueueBindAsync(consumer, Exchange, type, cancellationToken: ct);
        }

        Task QueueAsync(string name, Dictionary<string, object?> arguments)
        {
            arguments["x-queue-type"] = "quorum";
            return channel.QueueDeclareAsync(name, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: ct);
        }

        static Dictionary<string, object?> MovesTo(string queue, Dictionary<string, object?> arguments)
        {
            arguments["x-dead-letter-exchange"] = "";
            arguments["x-dead-letter-routing-key"] = queue;
            // Keeps the message until the other queue has it. The default could lose it. Needs reject-publish.
            arguments["x-dead-letter-strategy"] = "at-least-once";
            arguments["x-overflow"] = "reject-publish";
            return arguments;
        }
    }

    /// <summary>Throws if the broker does not confirm in time, refuses the message, or has no queue for a mandatory one.</summary>
    public static async Task PublishAsync(
        IChannel channel, string exchange, string routingKey, bool mandatory, BasicProperties properties, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try { await channel.BasicPublishAsync(exchange, routingKey, mandatory, properties, body, timeout.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("The broker did not confirm the message in time."); }
    }
}

/// <summary>Publishes to RabbitMQ. It reconnects when it is used again after a failure.</summary>
public sealed class RabbitMqTransport(
    RabbitMqAddress address, IEnumerable<Subscription> subscriptions, IOptions<MessagingOptions> options) : IMessageTransport, IAsyncDisposable
{
    private readonly Subscription[] _subscriptions = [.. subscriptions];
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(Guid messageId, string messageType, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                await CloseAsync();
                _connection = await RabbitMqTopology.ConnectAsync(address, "relay", ct);
                var channel = await RabbitMqTopology.OpenChannelAsync(_connection, 1, ct);
                // Also done by the consumers. Whoever starts first must not publish before the queues exist.
                await RabbitMqTopology.DeclareAsync(channel, _subscriptions, options.Value.Delays, ct);
                _channel = channel;
            }
            var properties = new BasicProperties
            {
                MessageId = messageId.ToString(), Type = messageType, ContentType = "application/json", DeliveryMode = DeliveryModes.Persistent,
            };
            // Without a subscriber the broker drops the event, which is right. With one, a missing queue is a failure.
            var mandatory = _subscriptions.Any(s => s.MessageTypes.Contains(messageType));
            await RabbitMqTopology.PublishAsync(_channel, RabbitMqTopology.Exchange, messageType, mandatory, properties, payload, ct);
        }
        catch
        {
            await CloseAsync(); // The next message starts afresh, and declares a queue that someone deleted.
            throw;
        }
        finally { _lock.Release(); }
    }

    private async Task CloseAsync()
    {
        var connection = _connection;
        (_connection, _channel) = (null, null);
        if (connection is null) return;
        try { await connection.DisposeAsync(); }
        catch (Exception) { /* It was broken already. */ }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _lock.Dispose();
    }
}

/// <summary>Runs every subscription. A message is acknowledged only after it was handled, or stored in the next queue.</summary>
public sealed partial class RabbitMqConsumers(
    RabbitMqAddress address, IEnumerable<Subscription> subscriptions, IMessageProcessor processor, IOptions<MessagingOptions> options,
    ILogger<RabbitMqConsumers> logger) : BackgroundService
{
    internal const string AttemptHeader = "x-attempt";
    private const string ErrorHeader = "x-error";
    private const ushort Concurrency = 4;
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(subscriptions.Select(s => RunAsync(s, stoppingToken)));

    private async Task RunAsync(Subscription subscription, CancellationToken ct)
    {
        await Task.Yield();
        var backoff = TimeSpan.FromSeconds(1);
        while (!ct.IsCancellationRequested)
        {
            try { await ConsumeAsync(subscription, () => backoff = TimeSpan.FromSeconds(1), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception e)
            {
                LogDisconnected(e, subscription.Consumer, backoff.TotalSeconds);
                await Task.Delay(backoff, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
            }
        }
    }

    /// <summary>Returns only by an exception. Whatever is not acknowledged by then is delivered again.</summary>
    private async Task ConsumeAsync(Subscription subscription, Action connected, CancellationToken ct)
    {
        await using var connection = await RabbitMqTopology.ConnectAsync(address, subscription.Consumer, ct);
        await using var channel = await RabbitMqTopology.OpenChannelAsync(connection, Concurrency, ct);
        await RabbitMqTopology.DeclareAsync(channel, [subscription], options.Value.Delays, ct);
        await channel.BasicQosAsync(0, Concurrency, false, ct);

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, reason) => { ended.TrySetException(new IOException($"Channel closed: {reason.ReplyText}")); return Task.CompletedTask; };
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.UnregisteredAsync += (_, _) => { ended.TrySetException(new IOException("The queue was deleted.")); return Task.CompletedTask; };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                await HandleAsync(subscription, channel, delivery, ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
            }
            catch (Exception e) { ended.TrySetException(e); }
        };
        await channel.BasicConsumeAsync(subscription.Consumer, autoAck: false, consumer, ct);
        connected();
        await ended.Task.WaitAsync(ct);
    }

    private async Task HandleAsync(Subscription subscription, IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        var body = delivery.Body.ToArray(); // The client reuses the buffer.
        try { await processor.ProcessAsync(subscription, body, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            var attempt = Attempt(delivery.BasicProperties);
            var delays = options.Value.Delays;
            // The error text can hold personal data, so the message gets only the type.
            var properties = new BasicProperties
            {
                MessageId = delivery.BasicProperties.MessageId, Type = delivery.BasicProperties.Type, ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Headers = new Dictionary<string, object?> { [AttemptHeader] = attempt + 1, [ErrorHeader] = e.GetType().Name },
            };
            var final = e is JsonException || attempt > delays.Count;
            var queue = final ? RabbitMqTopology.DeadLetterQueue(subscription.Consumer) : RabbitMqTopology.RetryQueue(subscription.Consumer, delays[attempt - 1]);
            // First stored there, then acknowledged here. A crash in between causes a duplicate, never a loss.
            await RabbitMqTopology.PublishAsync(channel, "", queue, true, properties, body, ct);
            if (final) LogDeadLetter(e, subscription.Consumer, properties.MessageId, attempt);
            else LogRetry(e, subscription.Consumer, properties.MessageId, attempt, delays[attempt - 1].TotalSeconds);
        }
    }

    private static int Attempt(IReadOnlyBasicProperties properties) =>
        properties.Headers?.TryGetValue(AttemptHeader, out var value) == true && value is int attempt and > 0 ? attempt : 1;

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Consumer} failed on message {MessageId}, attempt {Attempt}. Next attempt in {Seconds} s")]
    private partial void LogRetry(Exception exception, string consumer, string? messageId, int attempt, double seconds);

    // Operations must be alerted on this event.
    [LoggerMessage(EventName = "MessageDeadLettered", Level = LogLevel.Critical, Message = "{Consumer} gave up on message {MessageId} after attempt {Attempt}; it is in the dead letter queue")]
    private partial void LogDeadLetter(Exception exception, string consumer, string? messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Consumer} lost its connection to the broker. Next attempt in {Seconds} s")]
    private partial void LogDisconnected(Exception exception, string consumer, double seconds);
}

/// <summary>For operators, after the cause of the failures is fixed.</summary>
public interface IDeadLetters
{
    /// <summary>Gives the messages that are in the dead letter queue now to the consumer again, with all attempts.</summary>
    /// <returns>How many.</returns>
    Task<int> ReplayAsync(string consumer, CancellationToken ct);
}

public sealed class DeadLetters(RabbitMqAddress address, IEnumerable<Subscription> subscriptions, IOptions<MessagingOptions> options) : IDeadLetters
{
    public async Task<int> ReplayAsync(string consumer, CancellationToken ct)
    {
        var subscription = subscriptions.SingleOrDefault(s => s.Consumer == consumer)
            ?? throw new ArgumentException($"Unknown consumer. Known: {string.Join(", ", subscriptions.Select(s => s.Consumer))}", nameof(consumer));
        await using var connection = await RabbitMqTopology.ConnectAsync(address, "replay", ct);
        await using var channel = await RabbitMqTopology.OpenChannelAsync(connection, 1, ct);
        await RabbitMqTopology.DeclareAsync(channel, [subscription], options.Value.Delays, ct);
        var queue = RabbitMqTopology.DeadLetterQueue(consumer);
        // A message that fails again during the replay is not taken a second time.
        var count = await channel.MessageCountAsync(queue, ct);
        var replayed = 0;
        for (; replayed < count && await channel.BasicGetAsync(queue, autoAck: false, ct) is { } message; replayed++)
        {
            var properties = new BasicProperties
            {
                MessageId = message.BasicProperties.MessageId, Type = message.BasicProperties.Type, ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
            };
            await RabbitMqTopology.PublishAsync(channel, "", consumer, true, properties, message.Body, ct);
            await channel.BasicAckAsync(message.DeliveryTag, false, ct);
        }
        return replayed;
    }
}

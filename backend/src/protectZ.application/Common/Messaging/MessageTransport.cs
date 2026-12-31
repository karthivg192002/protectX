using Microsoft.Extensions.Logging;

namespace protectZ.application.Common.Messaging;

/// <summary>Carries messages from the outbox to the consumers. RabbitMqTransport is the real one.</summary>
public interface IMessageTransport
{
    /// <summary>Returns when the message is safe. If it throws, the message stays in the outbox.</summary>
    Task PublishAsync(Guid messageId, string messageType, ReadOnlyMemory<byte> payload, CancellationToken ct);
}

/// <summary>
/// For development without RabbitMQ: calls the consumers directly. There are no retries and no dead letter queue, so a
/// message that fails is lost. The API does not start with it outside development.
/// </summary>
public sealed partial class DirectTransport(
    IEnumerable<Subscription> subscriptions, IMessageProcessor processor, ILogger<DirectTransport> logger) : IMessageTransport
{
    public async Task PublishAsync(Guid messageId, string messageType, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        foreach (var subscription in subscriptions.Where(s => s.MessageTypes.Contains(messageType)))
        {
            try { await processor.ProcessAsync(subscription, payload, ct); }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                LogLost(e, subscription.Consumer, messageId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Consumer} failed on message {MessageId}, which is lost because RabbitMQ is not configured")]
    private partial void LogLost(Exception exception, string consumer, Guid messageId);
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using protectZ.application.Common.Persistence;

namespace protectZ.application.Common.Messaging;

public interface IMessageProcessor
{
    /// <summary>Handles a delivered message, unless this consumer has done so already.</summary>
    /// <exception cref="JsonException">The message cannot be read. Trying again is pointless.</exception>
    Task ProcessAsync(Subscription subscription, ReadOnlyMemory<byte> payload, CancellationToken ct);
}

public sealed partial class MessageProcessor(IServiceScopeFactory scopes, ILogger<MessageProcessor> logger) : IMessageProcessor
{
    private static readonly Func<ILogger, Guid, string, IDisposable?> LogContext =
        LoggerMessage.DefineScope<Guid, string>("Message {MessageId} {CorrelationId}");

    public async Task ProcessAsync(Subscription subscription, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<Envelope>(payload.Span, Messages.Json) ?? throw new JsonException("The message is empty.");
        using var context = LogContext(logger, message.MessageId, message.CorrelationId);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        if (message.OrganizationId is { } organizationId)
        {
            await services.GetRequiredService<ITenantSession>().RunAsync(organizationId, HandleOnceAsync, ct);
            return;
        }
        var ops = services.GetRequiredService<OpsDbContext>();
        await using var transaction = await ops.Database.BeginTransactionAsync(ct);
        await HandleOnceAsync(ops, ct);
        await transaction.CommitAsync(ct);

        async Task<bool> HandleOnceAsync(ProtectZDbContext db, CancellationToken token)
        {
            // First, so that a second delivery at the same moment waits here until the first is committed or rolled back.
            var isNew = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO public.inbox_messages (consumer, message_id, organization_id)
                VALUES ({subscription.Consumer}, {message.MessageId}, {message.OrganizationId}) ON CONFLICT DO NOTHING
                """, token) == 1;
            if (isNew)
            {
                await ((MessageHandler)services.GetRequiredService(subscription.Handler)).HandleAsync(message, db, token);
                await db.SaveChangesAsync(token);
            }
            else LogDuplicate(subscription.Consumer, message.MessageId);
            return isNew;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Consumer} has already handled message {MessageId}")]
    private partial void LogDuplicate(string consumer, Guid messageId);
}

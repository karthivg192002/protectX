using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Messaging;

namespace protectZ.application.Common.Messaging;

/// <summary>
/// Content of a message. Put the record in the Contracts folder of the module that sends it. It holds IDs and states,
/// never secrets or personal data. Adding a property keeps the version; any other change needs a new type.
/// </summary>
public abstract record MessageData
{
    /// <summary>Name and version, such as asset.registered.v1. Consumers subscribe to it.</summary>
    [JsonIgnore]
    public abstract string MessageType { get; }
}

/// <summary>What is sent. See docs/05-api/03-event-contracts.md.</summary>
public sealed record Envelope(
    [property: JsonRequired] Guid MessageId, [property: JsonRequired] string Type, [property: JsonRequired] int Version,
    Guid? OrganizationId, DateTimeOffset OccurredAt, string CorrelationId, Guid? CausationId, [property: JsonRequired] JsonElement Data)
{
    public T Read<T>() where T : MessageData => Data.Deserialize<T>(Messages.Json) ?? throw new JsonException("The message has no data.");
}

/// <summary>
/// Handles messages for one consumer. Changes made through <c>db</c> are saved together with the inbox entry, so they
/// happen once however often a message arrives. Anything else, such as an email, can happen again after a crash.
/// Throw to try again later. Messages can arrive in any order.
/// </summary>
public abstract class MessageHandler
{
    /// <param name="message">The message.</param>
    /// <param name="db">
    /// Limited to the organization of the message, so another tenant's ID finds nothing. For a message without an
    /// organization it is the platform role, which can reach hardly any table.
    /// </param>
    /// <param name="ct">Cancellation.</param>
    public abstract Task HandleAsync(Envelope message, ProtectZDbContext db, CancellationToken ct);
}

/// <summary>Which handler gets which types. The consumer name is also the name of its queue, so never change it.</summary>
public sealed record Subscription(string Consumer, Type Handler, IReadOnlyList<string> MessageTypes);

public static class Messages
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Adds a message to the outbox. Save it in the transaction of the change. In an organization session use the Publish
    /// method of the scope, which does this.
    /// </summary>
    public static void AddMessage(this ProtectZDbContext db, Guid? organizationId, string correlationId, MessageData data, Guid? causationId = null)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var separator = data.MessageType.LastIndexOf(".v", StringComparison.Ordinal);
        var envelope = new Envelope(id, data.MessageType[..separator], int.Parse(data.MessageType[(separator + 2)..], CultureInfo.InvariantCulture),
            organizationId, now, correlationId, causationId, JsonSerializer.SerializeToElement(data, data.GetType(), Json));
        db.Add(new OutboxMessage
        {
            Id = id, OrganizationId = organizationId, MessageType = data.MessageType, OccurredAt = now, Payload = JsonSerializer.Serialize(envelope, Json),
        });
    }

    public static IServiceCollection AddMessageHandler<T>(this IServiceCollection services, string consumer, params string[] messageTypes)
        where T : MessageHandler =>
        services.AddScoped<T>().AddSingleton(new Subscription(consumer, typeof(T), messageTypes));
}

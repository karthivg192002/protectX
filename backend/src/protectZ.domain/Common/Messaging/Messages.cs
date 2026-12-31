using System.ComponentModel.DataAnnotations.Schema;

namespace protectZ.domain.Common.Messaging;

/// <summary>
/// A message that waits to be sent. It is saved in the transaction of the change it reports, so neither exists without
/// the other. Without an organization it belongs to the platform, such as an email to someone who registers.
/// </summary>
[Table("outbox_messages")]
public sealed class OutboxMessage
{
    /// <summary>Also the ID of the message. UUIDv7, so ordering by it is ordering by time.</summary>
    public required Guid Id { get; init; }
    public Guid? OrganizationId { get; init; }

    /// <summary>Type and version, such as asset.registered.v1.</summary>
    public required string MessageType { get; init; }

    /// <summary>The whole envelope as JSON.</summary>
    public required string Payload { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? PublishedAt { get; private set; }
}

/// <summary>Records that a consumer has handled a message, so that a second delivery has no effect.</summary>
[Table("inbox_messages")]
public sealed class InboxMessage
{
    public required string Consumer { get; init; }
    public required Guid MessageId { get; init; }
    public Guid? OrganizationId { get; init; }
    public DateTimeOffset ProcessedAt { get; private set; }
}

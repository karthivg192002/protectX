using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Common.Audit;

public enum AuditActorType { User, System }

/// <summary>
/// One security-relevant change in an organization. The application can add and read rows, not change or delete them.
/// Rows never hold names or email addresses, only IDs, so that erasing a user does not break the hash chain.
/// </summary>
[Table("audit_logs")]
public sealed class AuditLog : AppendOnlyEntity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required AuditActorType ActorType { get; init; }
    public Guid? ActorId { get; init; }

    /// <summary>What was done, such as member.removed.</summary>
    public required string Action { get; init; }

    /// <summary>What kind of ID TargetId is, such as user. For changes to a member it is the user, which outlives the membership.</summary>
    public required string TargetType { get; init; }
    public Guid? TargetId { get; init; }
    public required string CorrelationId { get; init; }

    /// <summary>JSON object.</summary>
    public required string Data { get; init; }

    // Written by a database trigger, together with CreatedAt.
    public long ChainSeq { get; private set; }
    public byte[]? PrevHash { get; private set; }
    public byte[] Hash { get; private set; } = [];
}

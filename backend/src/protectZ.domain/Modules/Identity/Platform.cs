using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Net;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Identity;

/// <summary>
/// A user who runs the platform (CL-21). Separate from organization roles: an operator sees organizations and users and
/// can unlock, disable and enable accounts and end sessions, but cannot read an organization's data. Granted and
/// revoked only from the command line with the migrator's database login, never through the API.
/// </summary>
[Table("platform_operators")]
public sealed class PlatformOperator : Entity
{
    public required Guid UserId { get; init; }
}

public enum PlatformAction { OperatorGranted, OperatorRevoked, UserDisabled, UserEnabled, UserUnlocked, SessionsEnded, MfaReset }

/// <summary>What platform operators did. Append-only.</summary>
[Table("platform_audit_events")]
public sealed class PlatformAuditEvent : AppendOnlyEntity
{
    /// <summary>Null when done from the command line.</summary>
    public Guid? ActorId { get; init; }
    public required PlatformAction Action { get; init; }
    public Guid? TargetUserId { get; init; }

    /// <summary>Why, in the operator's words.</summary>
    [MaxLength(500)]
    public required string Reason { get; init; }
    public IPAddress? Ip { get; init; }
    [MaxLength(100)]
    public required string CorrelationId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}

using System.ComponentModel.DataAnnotations.Schema;
using System.Net;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Identity;

/// <summary>One signed-in device. All refresh tokens of a session form one family.</summary>
[Table("user_sessions")]
public sealed class UserSession : Entity
{
    public required Guid UserId { get; init; }
    public required string Device { get; init; }
    public required IPAddress Ip { get; init; }

    /// <summary>Absolute end. Refreshing never extends it.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Null when the user signed in with a password only. Privileged roles then have no permissions (FR-IAM-004).</summary>
    public DateTimeOffset? MfaVerifiedAt { get; set; }
}

[Table("refresh_tokens")]
public sealed class RefreshToken : Entity
{
    public required Guid SessionId { get; init; }

    /// <summary>Hash only. The token itself is never stored.</summary>
    public required byte[] TokenHash { get; init; }
    public Guid? ReplacedById { get; set; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}

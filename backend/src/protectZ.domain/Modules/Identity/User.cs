using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Identity;

public enum UserStatus { Pending, Active, Disabled }

/// <summary>Global, not tenant-owned: one person may belong to several organizations.</summary>
[Table("users")]
public sealed class User : Entity
{
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public string? PasswordHash { get; set; }
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    public UserStatus Status { get; set; } = UserStatus.Pending;
    public required string SecurityStamp { get; set; }

    /// <summary>Failures from all addresses since <see cref="FailureWindowStartedAt"/>. Cleared by a successful sign-in.</summary>
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? FailureWindowStartedAt { get; set; }

    /// <summary>Lock of the whole account. Locks of single addresses are in <see cref="SignInFailure"/>.</summary>
    public DateTimeOffset? LockedUntil { get; set; }
}

/// <summary>
/// Failed passwords and codes for one account from one client address, in a time window. Locking per address means
/// that a stranger who knows an email address locks out only themselves, not the owner (review finding R5).
/// </summary>
[Table("sign_in_failures")]
public sealed class SignInFailure : Entity
{
    public required Guid UserId { get; init; }
    /// <summary>The client's IP address as text.</summary>
    [MaxLength(45)]
    public required string Client { get; init; }
    public int Failures { get; set; }
    public DateTimeOffset WindowStartedAt { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}

using System.ComponentModel.DataAnnotations.Schema;
using System.Net;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Identity;

public enum UserTokenPurpose { VerifyEmail, PasswordReset, MfaChallenge, AccountUnlock }

/// <summary>Single-use token: sent by email, or given to the client between the password and the MFA code.</summary>
[Table("user_tokens")]
public sealed class UserToken : Entity
{
    public required Guid UserId { get; init; }
    public required UserTokenPurpose Purpose { get; init; }

    /// <summary>Hash only. The token itself is never stored.</summary>
    public required byte[] TokenHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}

public enum AuthEventType
{
    RegistrationRequested, RegistrationThrottled, EmailVerified,
    LoginSucceeded, LoginFailed, LoginLocked, RefreshTokenReused, SessionRevoked,
    PasswordResetRequested, PasswordResetThrottled, PasswordReset,
    MfaEnabled, MfaFailed, RecoveryCodeUsed,
    AccountLocked, AccountUnlocked,
    MfaDisabled, MfaReset, OrganizationCreated, InvitationSent,
}

/// <summary>Security history from before a tenant is chosen. Append-only; tenant actions go to audit_logs.</summary>
[Table("auth_events")]
public sealed class AuthEvent : AppendOnlyEntity
{
    public Guid? UserId { get; init; }

    /// <summary>Set also when no account exists for the address.</summary>
    public byte[]? EmailHash { get; init; }
    public required AuthEventType Event { get; init; }
    public IPAddress? Ip { get; init; }
    public required string CorrelationId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}

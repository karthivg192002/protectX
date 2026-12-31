using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Identity;

public enum MfaType { Totp }

[Table("user_mfa_methods")]
public sealed class UserMfaMethod : Entity
{
    public required Guid UserId { get; init; }
    public required MfaType Type { get; init; }

    /// <summary>Encrypted secret in use. Null until the first confirmation.</summary>
    public byte[]? SecretEnc { get; set; }

    /// <summary>Encrypted new secret. The one in use stays valid until a code from the new one is confirmed.</summary>
    public byte[]? PendingSecretEnc { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }

    /// <summary>Time step of the last accepted code. Codes of this step or earlier are refused, so none works twice.</summary>
    public long? LastUsedStep { get; set; }
}

[Table("user_recovery_codes")]
public sealed class UserRecoveryCode : Entity
{
    public required Guid UserId { get; init; }

    /// <summary>Hash only. The code itself is shown once and never stored.</summary>
    public required byte[] CodeHash { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}

using System.ComponentModel.DataAnnotations;
using protectZ.api.Common;

namespace protectZ.api.Modules.Identity;

public sealed record RegisterRequest(
    [Required, MaxLength(254), EmailAddressOnly] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    [Required, StringLength(200, MinimumLength = 1), NoControlCharacters] string DisplayName);

public sealed record VerifyEmailRequest([Required, MaxLength(100)] string Token, [Required, MaxLength(128)] string Password);

public sealed record LoginRequest(
    [Required, MaxLength(254), NoControlCharacters] string Email,
    [Required, MaxLength(128)] string Password);

public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn);

/// <summary>Answer of login when the account uses MFA. Send the ID and a code to mfa/verify within 5 minutes.</summary>
public sealed record MfaRequiredResponse(string ChallengeId)
{
    public bool MfaRequired => true;
}

public sealed record MfaVerifyRequest([Required, MaxLength(100)] string ChallengeId, [Required, MaxLength(50)] string Code);

public sealed record MfaEnrolRequest([Required, MaxLength(128)] string Password);

public sealed record MfaConfirmRequest([Required, MaxLength(50)] string Code);

/// <param name="Password">Current password.</param>
/// <param name="Code">Authenticator code or recovery code.</param>
public sealed record MfaDisableRequest([Required, MaxLength(128)] string Password, [Required, MaxLength(50)] string Code);

public sealed record MfaEnrolResponse(string Secret, string Uri);

public sealed record MfaConfirmResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record UnlockRequest([Required, MaxLength(100)] string Token);

public sealed record ForgotPasswordRequest([Required, MaxLength(254), EmailAddressOnly] string Email);

public sealed record ResetPasswordRequest(
    [Required, MaxLength(100)] string Token,
    [Required, StringLength(128, MinimumLength = 12)] string Password);

public sealed record SessionResponse(
    Guid Id, string Device, string Ip, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, bool Current);

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OtpNet;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

public sealed record MfaEnrolment(string Secret, string Uri);

public interface IMfaService
{
    /// <summary>Second step of login. Accepts an authenticator code or a recovery code.</summary>
    Task<SignIn> VerifyAsync(string challenge, string code, ClientInfo client, CancellationToken ct);

    /// <summary>Creates a secret for an authenticator app. Nothing changes until <see cref="ConfirmAsync"/>.</summary>
    Task<MfaEnrolment> EnrolAsync(Guid userId, Guid sessionId, string password, ClientInfo client, CancellationToken ct);

    /// <summary>Turns the new secret on and returns new recovery codes, which cannot be shown again.</summary>
    Task<IReadOnlyList<string>> ConfirmAsync(Guid userId, Guid sessionId, string code, ClientInfo client, CancellationToken ct);

    /// <summary>
    /// Turns MFA off. Needs the password, a code and a session that passed MFA. Sessions stay, but count as not verified,
    /// so privileged roles have no permissions until MFA is set up again.
    /// </summary>
    Task DisableAsync(Guid userId, Guid sessionId, string password, string code, ClientInfo client, CancellationToken ct);
}

public sealed class MfaService(
    AuthDbContext db, IDataProtectionProvider protection, IPasswordHasher<User> hasher, IEmailComposer emails, IOptions<WebAppOptions> webApp,
    IOptions<IdentityOptions> identity, TimeProvider time) : IMfaService
{
    private const string Issuer = "protectZ";
    private const int RecoveryCodeCount = 10;

    public async Task<SignIn> VerifyAsync(string challenge, string code, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = OpaqueToken.Hash(challenge);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var userId = await db.Set<UserToken>()
            .Where(t => t.TokenHash == hash && t.Purpose == UserTokenPurpose.MfaChallenge && t.UsedAt == null && t.ExpiresAt > now)
            .Select(t => (Guid?)t.UserId).SingleOrDefaultAsync(ct) ?? throw InvalidChallenge();

        // Attempts for one user run one after the other. Codes have only 6 digits, so parallel guesses must not slip past the lock.
        var user = await db.LockUserAsync(userId, ct);
        if (user.Status != UserStatus.Active) throw InvalidChallenge();
        if (await db.IsLockedAsync(user, client, now, ct)) throw InvalidCode();

        var method = await db.Set<UserMfaMethod>().SingleOrDefaultAsync(m => m.UserId == userId && m.Type == MfaType.Totp && m.SecretEnc != null, ct)
            ?? throw InvalidChallenge(); // MFA was turned off since the password was entered.
        var step = MatchTotp(Unprotect(method.SecretEnc!, userId), code, now);
        var isNewStep = step is not null && !(step <= method.LastUsedStep);
        var isRecovery = step is null && await UseRecoveryCodeAsync(userId, code, now, ct);
        if (!isNewStep && !isRecovery)
        {
            db.Add(AuthEvents.Create(AuthEventType.MfaFailed, client, now, userId));
            await db.SaveChangesAsync(ct);
            var newLock = await db.CountFailureAsync(userId, client, now, ct);
            if (newLock) await db.NotifyLockAsync(userId, client, emails, webApp.Value, now, ct);
            await transaction.CommitAsync(ct);
            throw InvalidCode();
        }
        if (isNewStep) method.LastUsedStep = step;

        if (!await db.UseTokenAsync(hash, UserTokenPurpose.MfaChallenge, now, ct)) throw InvalidChallenge();
        if (isRecovery) db.Add(AuthEvents.Create(AuthEventType.RecoveryCodeUsed, client, now, userId));
        if (isRecovery) Notify(user.Email, client, "A recovery code was used", "Someone signed in to your account with a recovery code.");
        var signIn = await db.AddSignInAsync(user, client, now, mfaVerifiedAt: now, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return signIn;
    }

    public async Task<MfaEnrolment> EnrolAsync(Guid userId, Guid sessionId, string password, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        // Without this, a stolen access token would be enough to lock the owner out of the account.
        var locked = await db.IsLockedAsync(user, client, now, ct);
        if (locked || hasher.VerifyHashedPassword(user, user.PasswordHash!, password) == PasswordVerificationResult.Failed)
        {
            if (!locked && await db.CountFailureAsync(userId, client, now, ct)) await db.NotifyLockAsync(userId, client, emails, webApp.Value, now, ct);
            await transaction.CommitAsync(ct);
            throw new ValidationException("password", "The password is not correct.");
        }

        var method = await db.Set<UserMfaMethod>().SingleOrDefaultAsync(m => m.UserId == userId && m.Type == MfaType.Totp, ct);
        if (method?.ConfirmedAt is not null) await RequireMfaSessionAsync(sessionId, ct);
        if (method is null) db.Add(method = new UserMfaMethod { UserId = userId, Type = MfaType.Totp });

        var secret = RandomNumberGenerator.GetBytes(20); // RFC 4226 recommends 160 bits.
        method.PendingSecretEnc = Protector(userId).Protect(secret);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(Base32Encoding.ToString(secret), new OtpUri(OtpType.Totp, secret, user.Email, Issuer).ToString());
    }

    public async Task<IReadOnlyList<string>> ConfirmAsync(Guid userId, Guid sessionId, string code, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        var method = await db.Set<UserMfaMethod>().SingleOrDefaultAsync(m => m.UserId == userId && m.Type == MfaType.Totp, ct);
        if (method?.PendingSecretEnc is null) throw new ConflictException("Start the enrolment first.", "mfa_not_started");
        if (method.ConfirmedAt is not null) await RequireMfaSessionAsync(sessionId, ct);
        var step = MatchTotp(Unprotect(method.PendingSecretEnc, userId), code, now)
            ?? throw new ValidationException("code", "The code is not correct. Check the clock of your device and try again.");

        (method.SecretEnc, method.PendingSecretEnc, method.ConfirmedAt, method.LastUsedStep) = (method.PendingSecretEnc, null, now, step);
        await db.Set<UserRecoveryCode>().Where(c => c.UserId == userId && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now), ct);
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => NewRecoveryCode()).ToList();
        db.AddRange(codes.Select(c => new UserRecoveryCode { UserId = userId, CodeHash = OpaqueToken.Hash(Normalize(c)) }));
        (await db.Set<UserSession>().SingleAsync(s => s.Id == sessionId, ct)).MfaVerifiedAt = now;
        // The others began without this authenticator (review finding R7).
        await db.Set<UserSession>().Where(s => s.UserId == userId && s.Id != sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
        db.Add(AuthEvents.Create(AuthEventType.MfaEnabled, client, now, userId));
        Notify(user.Email, client, "Two-step sign-in was set up", "An authenticator app was set up for your account. Earlier recovery codes no longer work, and other devices were signed out.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return codes;
    }

    public async Task DisableAsync(Guid userId, Guid sessionId, string password, string code, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        var method = await db.Set<UserMfaMethod>().SingleOrDefaultAsync(m => m.UserId == userId && m.Type == MfaType.Totp && m.SecretEnc != null, ct)
            ?? throw new ConflictException("Two-step sign-in is not on.", "mfa_not_enabled");
        await RequireMfaSessionAsync(sessionId, ct);
        if (await db.Set<PlatformOperator>().AnyAsync(o => o.UserId == userId, ct))
            throw new ConflictException("Platform operators must keep two-step sign-in.", "operator_needs_mfa");

        var locked = await db.IsLockedAsync(user, client, now, ct);
        var passwordOk = !locked && hasher.VerifyHashedPassword(user, user.PasswordHash!, password) != PasswordVerificationResult.Failed;
        var step = passwordOk ? MatchTotp(Unprotect(method.SecretEnc!, userId), code, now) : null;
        var codeOk = step is not null ? !(step <= method.LastUsedStep) : passwordOk && await UseRecoveryCodeAsync(userId, code, now, ct);
        if (!codeOk)
        {
            if (!locked)
            {
                db.Add(AuthEvents.Create(AuthEventType.MfaFailed, client, now, userId));
                await db.SaveChangesAsync(ct);
                if (await db.CountFailureAsync(userId, client, now, ct)) await db.NotifyLockAsync(userId, client, emails, webApp.Value, now, ct);
            }
            await transaction.CommitAsync(ct);
            // One answer for both, so that a stolen session cannot be used to test passwords without the code.
            throw new ValidationException("password", "The password or the code is not correct.");
        }

        await db.RemoveMfaAsync(userId, now, ct);
        await db.Set<UserSession>().Where(s => s.UserId == userId && s.MfaVerifiedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MfaVerifiedAt, (DateTimeOffset?)null), ct);
        db.Add(AuthEvents.Create(AuthEventType.MfaDisabled, client, now, userId));
        Notify(user.Email, client, "Two-step sign-in was turned off", "Two-step sign-in was turned off for your account. Your recovery codes no longer work.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Replacing MFA needs a session that passed MFA. A recovery code counts, for someone who lost the device.</summary>
    private async Task RequireMfaSessionAsync(Guid sessionId, CancellationToken ct)
    {
        if (!await db.Set<UserSession>().AnyAsync(s => s.Id == sessionId && s.MfaVerifiedAt != null, ct))
            throw new ForbiddenException("Sign in again with your second factor first.", "mfa_required");
    }

    /// <returns>The time step of the code, or null if it is wrong. Clock difference: <see cref="IdentityOptions.TotpClockSteps"/> steps of 30 s.</returns>
    private long? MatchTotp(byte[] secret, string code, DateTimeOffset now)
    {
        var steps = identity.Value.TotpClockSteps;
        return new Totp(secret).VerifyTotp(now.UtcDateTime, code.Replace(" ", "", StringComparison.Ordinal), out var step, new VerificationWindow(steps, steps)) ? step : null;
    }

    private async Task<bool> UseRecoveryCodeAsync(Guid userId, string code, DateTimeOffset now, CancellationToken ct)
    {
        var hash = OpaqueToken.Hash(Normalize(code));
        return await db.Set<UserRecoveryCode>().Where(c => c.UserId == userId && c.CodeHash == hash && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now), ct) == 1;
    }

    /// <summary>80 random bits, such as ABCD-EFGH-2345-WXYZ. Too many to guess, so a fast hash is enough for storage.</summary>
    private static string NewRecoveryCode() =>
        string.Join('-', Base32Encoding.ToString(RandomNumberGenerator.GetBytes(10)).Chunk(4).Select(c => new string(c)));

    private static string Normalize(string code) => new([.. code.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant)]);

    /// <summary>Bound to the user, so a secret copied to another user's row cannot be decrypted.</summary>
    private IDataProtector Protector(Guid userId) => protection.CreateProtector("protectZ.mfa-secret.v1", userId.ToString());

    private byte[] Unprotect(byte[] secret, Guid userId) => Protector(userId).Unprotect(secret);

    /// <summary>Saved with the change it is about.</summary>
    private void Notify(string address, ClientInfo client, string subject, string text) =>
        db.AddMessage(null, client.CorrelationId, emails.Compose(address, subject, $"{text}\n\nIf this was not you, reset your password now."));

    private static UnauthenticatedException InvalidChallenge() => new("Sign in again.", "invalid_challenge");

    private static UnauthenticatedException InvalidCode() => new("The code is not correct.", "invalid_code");
}

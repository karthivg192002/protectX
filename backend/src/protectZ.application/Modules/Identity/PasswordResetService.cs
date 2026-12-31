using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Background;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

public interface IPasswordResetService
{
    /// <summary>
    /// Returns at once and does the work later, so neither the answer nor its timing shows whether the account exists.
    /// </summary>
    void RequestReset(string email, ClientInfo client);

    /// <summary>Sends the email if there is a verified account. Called in the background.</summary>
    Task SendLinkAsync(string email, ClientInfo client, CancellationToken ct);

    /// <summary>Sets the password and ends all sessions. It does not sign in, and MFA stays on.</summary>
    Task ResetAsync(string token, string password, ClientInfo client, CancellationToken ct);
}

public sealed class PasswordResetService(
    AuthDbContext db, IPasswordHasher<User> hasher, IBreachedPasswordChecker breached, IEmailComposer emails,
    IBackgroundWork background, IOptions<WebAppOptions> webApp, TimeProvider time) : IPasswordResetService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
    private const int MaxRequestsPerHour = 5;

    public void RequestReset(string email, ClientInfo client) => background.Enqueue((services, ct) =>
        services.GetRequiredService<IPasswordResetService>().SendLinkAsync(email, client, ct));

    public async Task SendLinkAsync(string email, ClientInfo client, CancellationToken ct)
    {
        var address = email.Trim();
        var now = time.GetUtcNow();
        var emailHash = AuthEvents.EmailHash(address);
        var since = now.AddHours(-1);
        var recent = await db.Set<AuthEvent>().CountAsync(
            e => e.EmailHash == emailHash && e.Event == AuthEventType.PasswordResetRequested && e.OccurredAt > since, ct);
        var throttled = recent >= MaxRequestsPerHour;
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == address, ct);
        db.Add(AuthEvents.Create(
            throttled ? AuthEventType.PasswordResetThrottled : AuthEventType.PasswordResetRequested, client, now, user?.Id, emailHash));
        if (throttled || user is not { Status: UserStatus.Active })
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.CancelTokensAsync(user.Id, UserTokenPurpose.PasswordReset, now, ct);
        var (token, hash) = OpaqueToken.Create();
        db.Add(new UserToken { UserId = user.Id, Purpose = UserTokenPurpose.PasswordReset, TokenHash = hash, ExpiresAt = now + TokenLifetime });
        // To the stored address, not the typed one. In the fragment, so that the token does not reach logs or referrers.
        db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Reset your password",
            $"Choose a new password. The link works once, for 30 minutes:\n\n{webApp.Value.PageUrl("reset-password")}#token={token}\n\n"
            + "If you did not ask for this, ignore this email. Your password has not changed.", now + TokenLifetime));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task ResetAsync(string token, string password, ClientInfo client, CancellationToken ct)
    {
        if (await breached.IsBreachedAsync(password, ct))
            throw new ValidationException("password", "This password appears in a known data breach. Choose another one.");
        var now = time.GetUtcNow();
        var hash = OpaqueToken.Hash(token);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await db.UseTokenAsync(hash, UserTokenPurpose.PasswordReset, now, ct)) throw InvalidLink();
        var userId = await db.Set<UserToken>().Where(t => t.TokenHash == hash).Select(t => t.UserId).SingleAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        if (user.Status != UserStatus.Active) throw InvalidLink();

        (user.PasswordHash, user.SecurityStamp) = (hasher.HashPassword(user, password), Guid.NewGuid().ToString("N"));
        await db.ClearFailuresAsync(user, client: null, ct);
        // Whoever knew the old password loses access, including a login that is waiting for its MFA code.
        await db.Set<UserSession>().Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
        await db.CancelTokensAsync(userId, UserTokenPurpose.MfaChallenge, now, ct);
        db.Add(AuthEvents.Create(AuthEventType.PasswordReset, client, now, userId));
        db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Your password was changed",
            "The password of your account was changed and all devices were signed out.\n\nIf this was not you, reset your password now."));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static ValidationException InvalidLink() => new("token", "The link is not valid or has expired. Ask for a new one.");
}

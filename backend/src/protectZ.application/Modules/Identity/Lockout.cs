using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

/// <summary>
/// Limits on wrong passwords and codes (CL-20, review finding R5). Two counters, each in a time window:
/// <list type="bullet">
/// <item>per account and client address: 5 failures in 15 minutes lock that address out of the account for 15 minutes;</item>
/// <item>per account, from all addresses: 20 failures in an hour lock the whole account for 15 minutes.</item>
/// </list>
/// A stranger who knows an email address therefore locks out only their own address, unless they use many addresses.
/// Every new lock emails the owner a link that ends all locks of the account at once, at most one link an hour.
/// Attempts during a lock are not counted, so a lock cannot be made longer by more attempts.
/// </summary>
internal static class Lockout
{
    public const int AddressLimit = 5;
    public const int AccountLimit = 20;
    public static readonly TimeSpan AddressWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan AccountWindow = TimeSpan.FromHours(1);
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan UnlockLinkLifetime = TimeSpan.FromHours(1);

    public static async Task<bool> IsLockedAsync(this AuthDbContext db, User user, ClientInfo client, DateTimeOffset now, CancellationToken ct) =>
        user.LockedUntil > now
        || await db.Set<SignInFailure>().AnyAsync(f => f.UserId == user.Id && f.Client == client.Ip.ToString() && f.LockedUntil > now, ct);

    /// <summary>Counts one failure in both counters. True if it started a lock. One statement each, so parallel attempts all count.</summary>
    public static async Task<bool> CountFailureAsync(this AuthDbContext db, Guid userId, ClientInfo client, DateTimeOffset now, CancellationToken ct)
    {
        var addressSince = now - AddressWindow;
        var addressFailures = (await db.Database.SqlQuery<int>($"""
            INSERT INTO public.sign_in_failures AS f (id, user_id, client, failures, window_started_at)
            VALUES ({Guid.CreateVersion7()}, {userId}, {client.Ip.ToString()}, 1, {now})
            ON CONFLICT (user_id, client) DO UPDATE SET
              failures = CASE WHEN f.window_started_at <= {addressSince} THEN 1 ELSE f.failures + 1 END,
              window_started_at = CASE WHEN f.window_started_at <= {addressSince} THEN {now} ELSE f.window_started_at END,
              locked_until = CASE WHEN f.window_started_at > {addressSince} AND f.failures + 1 >= {AddressLimit}
                THEN {now + LockTime} ELSE f.locked_until END
              , updated_at = {now}
            RETURNING f.failures AS "Value"
            """).ToListAsync(ct)).Single();

        var accountSince = now - AccountWindow;
        var accountFailures = (await db.Database.SqlQuery<int>($"""
            UPDATE public.users AS u SET
              failed_login_count = CASE WHEN u.failure_window_started_at IS NULL OR u.failure_window_started_at <= {accountSince}
                THEN 1 ELSE u.failed_login_count + 1 END,
              failure_window_started_at = CASE WHEN u.failure_window_started_at IS NULL OR u.failure_window_started_at <= {accountSince}
                THEN {now} ELSE u.failure_window_started_at END,
              locked_until = CASE WHEN u.failure_window_started_at > {accountSince} AND u.failed_login_count + 1 >= {AccountLimit}
                THEN {now + LockTime} ELSE u.locked_until END,
              updated_at = {now}
            WHERE u.id = {userId}
            RETURNING u.failed_login_count AS "Value"
            """).ToListAsync(ct)).Single();

        // Callers do not count during a lock, so reaching a limit means that this failure started one.
        return addressFailures == AddressLimit || accountFailures >= AccountLimit;
    }

    /// <summary>After a successful sign-in or a password reset. The caller saves.</summary>
    public static async Task ClearFailuresAsync(this AuthDbContext db, User user, ClientInfo? client, CancellationToken ct)
    {
        (user.FailedLoginCount, user.FailureWindowStartedAt, user.LockedUntil) = (0, null, null);
        // A sign-in clears only its own address: other addresses may belong to someone who is guessing.
        var address = client?.Ip.ToString();
        await db.Set<SignInFailure>().Where(f => f.UserId == user.Id && (client == null || f.Client == address)).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Records a new lock and emails the owner an unlock link, unless one was sent in the last hour. Saves.
    /// </summary>
    public static async Task NotifyLockAsync(
        this AuthDbContext db, Guid userId, ClientInfo client, IEmailComposer emails, WebAppOptions webApp, DateTimeOffset now, CancellationToken ct)
    {
        db.Add(AuthEvents.Create(AuthEventType.AccountLocked, client, now, userId));
        var user = await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        // A link lives one hour, so an unexpired one, used or not, means one was sent in the last hour.
        var recent = await db.Set<UserToken>().AnyAsync(t => t.UserId == userId && t.Purpose == UserTokenPurpose.AccountUnlock && t.ExpiresAt > now, ct);
        if (!recent && user.Status == UserStatus.Active)
        {
            var (token, hash) = OpaqueToken.Create();
            db.Add(new UserToken { UserId = userId, Purpose = UserTokenPurpose.AccountUnlock, TokenHash = hash, ExpiresAt = now + UnlockLinkLifetime });
            db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Sign-in to your account was paused",
                $"Someone entered a wrong password or code for your protectZ account several times, last from the address {client.Ip}. "
                + "Sign-in is paused for 15 minutes.\n\n"
                + $"If this was you, you can sign in again at once with this link. It works once, for 1 hour:\n\n{webApp.PageUrl("unlock")}#token={token}\n\n"
                + $"If this was not you, nobody has signed in. To be safe, choose a new password: {webApp.PageUrl("forgot-password")}",
                now + UnlockLinkLifetime));
        }
        await db.SaveChangesAsync(ct);
    }
}

public interface IAccountUnlockService
{
    /// <summary>Ends all locks of the account named by an unlock link. It does not sign in.</summary>
    Task UnlockAsync(string token, ClientInfo client, CancellationToken ct);
}

public sealed class AccountUnlockService(AuthDbContext db, TimeProvider time) : IAccountUnlockService
{
    public async Task UnlockAsync(string token, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = OpaqueToken.Hash(token);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await db.UseTokenAsync(hash, UserTokenPurpose.AccountUnlock, now, ct)) throw InvalidLink();
        var userId = await db.Set<UserToken>().Where(t => t.TokenHash == hash).Select(t => t.UserId).SingleAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        if (user.Status != UserStatus.Active) throw InvalidLink();
        await db.ClearFailuresAsync(user, client: null, ct);
        db.Add(AuthEvents.Create(AuthEventType.AccountUnlocked, client, now, userId));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static ValidationException InvalidLink() =>
        new("token", "The link is not valid or has expired. Use the newest email, or reset your password.");
}

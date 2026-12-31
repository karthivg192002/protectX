using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

/// <summary>Steps shared by login, MFA and password reset.</summary>
internal static class SignInSupport
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(14);

    /// <summary>Adds a new session and clears earlier failures of the account and this address. The caller saves.</summary>
    public static async Task<SignIn> AddSignInAsync(
        this AuthDbContext db, User user, ClientInfo client, DateTimeOffset now, DateTimeOffset? mfaVerifiedAt, CancellationToken ct)
    {
        await db.ClearFailuresAsync(user, client, ct);
        var session = new UserSession
        {
            UserId = user.Id, Device = client.Device, Ip = client.Ip, ExpiresAt = now + SessionLifetime, MfaVerifiedAt = mfaVerifiedAt,
        };
        var (value, token) = NewRefreshToken(session, now);
        db.AddRange(session, token, AuthEvents.Create(AuthEventType.LoginSucceeded, client, now, user.Id, AuthEvents.EmailHash(user.Email)));
        return new SignIn(user.Id, session.Id, value, token.ExpiresAt);
    }

    public static (string Value, RefreshToken Token) NewRefreshToken(UserSession session, DateTimeOffset now)
    {
        var (value, hash) = OpaqueToken.Create();
        var expires = now + RefreshLifetime;
        if (expires > session.ExpiresAt) expires = session.ExpiresAt;
        return (value, new RefreshToken { SessionId = session.Id, TokenHash = hash, ExpiresAt = expires });
    }

    /// <summary>Loads the user and makes other requests that change their sign-in data wait. Needs a transaction.</summary>
    public static async Task<User> LockUserAsync(this AuthDbContext db, Guid userId, CancellationToken ct) =>
        (await db.Set<User>().FromSql($"SELECT * FROM public.users WHERE id = {userId} FOR UPDATE").ToListAsync(ct)).Single();

    /// <summary>
    /// Uses a single-use token. False if it is unknown, expired or already used. One statement, so two simultaneous
    /// requests cannot both use it.
    /// </summary>
    public static async Task<bool> UseTokenAsync(this AuthDbContext db, byte[] hash, UserTokenPurpose purpose, DateTimeOffset now, CancellationToken ct) =>
        await db.Set<UserToken>()
            .Where(t => t.TokenHash == hash && t.Purpose == purpose && t.UsedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), ct) == 1;

    /// <summary>Deletes the authenticator, the recovery codes and sign-ins that wait for a code. The caller handles the sessions.</summary>
    public static async Task RemoveMfaAsync(this AuthDbContext db, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        await db.Set<UserMfaMethod>().Where(m => m.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<UserRecoveryCode>().Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.CancelTokensAsync(userId, UserTokenPurpose.MfaChallenge, now, ct);
    }

    /// <summary>Ends the user's unused tokens of one purpose.</summary>
    public static Task<int> CancelTokensAsync(this AuthDbContext db, Guid userId, UserTokenPurpose purpose, DateTimeOffset now, CancellationToken ct) =>
        db.Set<UserToken>().Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), ct);
}

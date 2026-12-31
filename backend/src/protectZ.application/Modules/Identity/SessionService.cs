using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Email;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

public sealed record SignIn(Guid UserId, Guid SessionId, string RefreshToken, DateTimeOffset RefreshExpiresAt);

/// <summary>Exactly one is set. The challenge is exchanged for a sign-in at <see cref="IMfaService.VerifyAsync"/>.</summary>
public sealed record LoginResult(SignIn? SignIn, string? MfaChallenge);

public sealed record ActiveSession(bool MfaVerified);

/// <summary>The signed-in user, for the web application's header and to lead users without MFA to set it up.</summary>
/// <param name="MfaEnabled">An authenticator is set up.</param>
/// <param name="MfaVerified">This session passed it.</param>
/// <param name="PlatformOperator">May use the platform pages (CL-21), once the session passed MFA.</param>
public sealed record CurrentUser(Guid Id, string Email, string DisplayName, bool MfaEnabled, bool MfaVerified, bool PlatformOperator);

public sealed record SessionInfo(Guid Id, string Device, string Ip, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public interface ISessionService
{
    Task<LoginResult> LoginAsync(string email, string password, ClientInfo client, CancellationToken ct);

    /// <summary>Exchanges a refresh token for a new one. Using a token twice ends the session.</summary>
    Task<SignIn> RefreshAsync(string refreshToken, ClientInfo client, CancellationToken ct);

    /// <summary>Succeeds also when the token is unknown.</summary>
    Task LogoutAsync(string refreshToken, ClientInfo client, CancellationToken ct);

    /// <summary>
    /// Null if the session has ended. Checked on every request, so a revoked session stops at once although its access
    /// token has not expired.
    /// </summary>
    Task<ActiveSession?> FindActiveAsync(Guid userId, Guid sessionId, CancellationToken ct);

    Task<Page<SessionInfo>> ListAsync(Guid userId, int limit, Cursor? after, CancellationToken ct);

    /// <exception cref="UnauthenticatedException">The session has ended.</exception>
    Task<CurrentUser> GetCurrentAsync(Guid userId, Guid sessionId, CancellationToken ct);

    Task RevokeAsync(Guid userId, Guid sessionId, ClientInfo client, CancellationToken ct);
}

public sealed class SessionService(
    AuthDbContext db, IPasswordHasher<User> hasher, IEmailComposer emails, IOptions<WebAppOptions> webApp,
    IOptions<IdentityOptions> identity, TimeProvider time) : ISessionService
{
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    // Verified when there is no account, so that both cases take the same time.
    private static string? _dummyHash;

    public async Task<LoginResult> LoginAsync(string email, string password, ClientInfo client, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        email = email.Trim();
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == email, ct);
        var hash = user?.PasswordHash ?? (_dummyHash ??= hasher.HashPassword(null!, "no such account"));
        var result = hasher.VerifyHashedPassword(null!, hash, password);

        var now = time.GetUtcNow();
        var emailHash = AuthEvents.EmailHash(email);
        var locked = user is not null && await db.IsLockedAsync(user, client, now, ct);
        if (user is null or { Status: UserStatus.Disabled } || locked || result == PasswordVerificationResult.Failed)
        {
            db.Add(AuthEvents.Create(locked ? AuthEventType.LoginLocked : AuthEventType.LoginFailed, client, now, user?.Id, emailHash));
            await db.SaveChangesAsync(ct);
            // Attempts while locked do not count, so that more attempts cannot make a lock longer.
            if (user is not null && !locked && await db.CountFailureAsync(user.Id, client, now, ct))
                await db.NotifyLockAsync(user.Id, client, emails, webApp.Value, now, ct);
            var rest = identity.Value.RefusedSignInTime - time.GetElapsedTime(started);
            if (rest > TimeSpan.Zero) await Task.Delay(rest, ct);
            // One answer for every reason, including the lock.
            throw new UnauthenticatedException("The email or password is not correct.", "invalid_credentials");
        }
        // Reached only with the right password, so this reveals nothing to a stranger.
        if (user.Status == UserStatus.Pending)
            throw new ForbiddenException("Verify your email address first. Register again to get a new link.", "email_not_verified");

        if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = hasher.HashPassword(user, password);
        if (await db.Set<UserMfaMethod>().AnyAsync(m => m.UserId == user.Id && m.ConfirmedAt != null, ct))
        {
            // The failure count stays: otherwise someone with the password could reset it and guess codes without limit.
            var (challenge, challengeHash) = OpaqueToken.Create();
            db.Add(new UserToken { UserId = user.Id, Purpose = UserTokenPurpose.MfaChallenge, TokenHash = challengeHash, ExpiresAt = now + ChallengeLifetime });
            await db.SaveChangesAsync(ct);
            return new LoginResult(null, challenge);
        }

        var signIn = await db.AddSignInAsync(user, client, now, mfaVerifiedAt: null, ct);
        await db.SaveChangesAsync(ct);
        return new LoginResult(signIn, null);
    }

    public async Task<SignIn> RefreshAsync(string refreshToken, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = OpaqueToken.Hash(refreshToken);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The lock makes two requests with the same token run one after the other: the second one is a reuse.
        var current = (await db.Set<RefreshToken>()
            .FromSql($"SELECT * FROM public.refresh_tokens WHERE token_hash = {hash} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();
        if (current is null) throw InvalidRefreshToken();

        var session = await db.Set<UserSession>().SingleAsync(s => s.Id == current.SessionId, ct);
        if (current.UsedAt is not null)
        {
            // Either the client or a thief has an old copy. We cannot tell which, so both lose the session.
            session.RevokedAt ??= now;
            db.Add(AuthEvents.Create(AuthEventType.RefreshTokenReused, client, now, session.UserId));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            throw InvalidRefreshToken();
        }
        if (current.ExpiresAt <= now || await FindActiveAsync(session.UserId, session.Id, ct) is null) throw InvalidRefreshToken();

        var (value, next) = SignInSupport.NewRefreshToken(session, now);
        (current.UsedAt, current.ReplacedById) = (now, next.Id);
        db.Add(next);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new SignIn(session.UserId, session.Id, value, next.ExpiresAt);
    }

    public async Task LogoutAsync(string refreshToken, ClientInfo client, CancellationToken ct)
    {
        var hash = OpaqueToken.Hash(refreshToken);
        var session = await (from t in db.Set<RefreshToken>()
                             join s in db.Set<UserSession>() on t.SessionId equals s.Id
                             where t.TokenHash == hash && s.RevokedAt == null
                             select s).SingleOrDefaultAsync(ct);
        if (session is not null) await RevokeAsync(session, client, ct);
    }

    public Task<ActiveSession?> FindActiveAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return (from s in db.Set<UserSession>()
                join u in db.Set<User>() on s.UserId equals u.Id
                where s.Id == sessionId && u.Id == userId && u.Status == UserStatus.Active && s.RevokedAt == null && s.ExpiresAt > now
                select new ActiveSession(s.MfaVerifiedAt != null)).SingleOrDefaultAsync(ct);
    }

    public async Task<CurrentUser> GetCurrentAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return await (from s in db.Set<UserSession>()
                      join u in db.Set<User>() on s.UserId equals u.Id
                      where s.Id == sessionId && u.Id == userId && u.Status == UserStatus.Active && s.RevokedAt == null && s.ExpiresAt > now
                      select new CurrentUser(u.Id, u.Email, u.DisplayName,
                          db.Set<UserMfaMethod>().Any(m => m.UserId == u.Id && m.Type == MfaType.Totp && m.SecretEnc != null),
                          s.MfaVerifiedAt != null,
                          db.Set<PlatformOperator>().Any(o => o.UserId == u.Id))).SingleOrDefaultAsync(ct)
            ?? throw new UnauthenticatedException("Sign in again.");
    }

    public async Task<Page<SessionInfo>> ListAsync(Guid userId, int limit, Cursor? after, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var query = db.Set<UserSession>().Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now);
        var page = await query.ToPageAsync(after, limit, ct);
        return page.Map(s => new SessionInfo(s.Id, s.Device, s.Ip.ToString(), s.CreatedAt, s.ExpiresAt));
    }

    public async Task RevokeAsync(Guid userId, Guid sessionId, ClientInfo client, CancellationToken ct)
    {
        var session = await db.Set<UserSession>()
            .SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null, ct)
            ?? throw new NotFoundException("No such session.");
        await RevokeAsync(session, client, ct);
    }

    private async Task RevokeAsync(UserSession session, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        session.RevokedAt = now;
        db.Add(AuthEvents.Create(AuthEventType.SessionRevoked, client, now, session.UserId));
        await db.SaveChangesAsync(ct);
    }

    private static UnauthenticatedException InvalidRefreshToken() => new("Sign in again.", "invalid_refresh_token");
}

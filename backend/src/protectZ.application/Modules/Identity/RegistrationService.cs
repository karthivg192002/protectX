using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

public interface IRegistrationService
{
    /// <summary>Behaves the same for new and known addresses; only the email that arrives differs.</summary>
    Task RegisterAsync(string email, string password, string displayName, ClientInfo client, CancellationToken ct);

    /// <summary>
    /// Activates the account. The password must be the one of the latest registration: the link alone is not enough,
    /// because a stranger who registers the same address also sends a valid link to its owner (P1-15).
    /// </summary>
    Task VerifyEmailAsync(string token, string password, ClientInfo client, CancellationToken ct);
}

public sealed class RegistrationService(
    AuthDbContext db, IPasswordHasher<User> hasher, IBreachedPasswordChecker breached, IEmailComposer emails,
    IOptions<WebAppOptions> webApp, TimeProvider time) : IRegistrationService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);
    private const int MaxEmailsPerHour = 5;

    public async Task RegisterAsync(string email, string password, string displayName, ClientInfo client, CancellationToken ct)
    {
        var address = email.Trim();
        if (await breached.IsBreachedAsync(password, ct))
            throw new ValidationException("password", "This password appears in a known data breach. Choose another one.");
        // Hashed for known addresses too, otherwise the response time would reveal them.
        var passwordHash = hasher.HashPassword(null!, password);

        var now = time.GetUtcNow();
        var emailHash = AuthEvents.EmailHash(address);
        var since = now.AddHours(-1);
        var recent = await db.Set<AuthEvent>().CountAsync(
            e => e.EmailHash == emailHash && e.Event == AuthEventType.RegistrationRequested && e.OccurredAt > since, ct);
        if (recent >= MaxEmailsPerHour)
        {
            db.Add(AuthEvents.Create(AuthEventType.RegistrationThrottled, client, now, emailHash: emailHash));
            await db.SaveChangesAsync(ct);
            return;
        }

        try
        {
            await SaveAsync(address, passwordHash, displayName.Trim(), emailHash, client, now, ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same address was registered at the same moment; that request sends the email.
        }
    }

    /// <summary>Saves the registration, if the account is not verified yet, and the email in any case.</summary>
    private async Task SaveAsync(
        string address, string passwordHash, string displayName, byte[] emailHash, ClientInfo client, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == address, ct);
        EmailRequested email;
        if (user is null or { Status: UserStatus.Pending })
        {
            if (user is null)
            {
                user = new User { Email = address, DisplayName = displayName, PasswordHash = passwordHash, SecurityStamp = NewStamp() };
                db.Add(user);
            }
            else
            {
                // Nobody has proved ownership yet. The latest registration replaces the earlier one and its link, so a
                // stranger who registered this address first cannot keep their password on the account.
                (user.DisplayName, user.PasswordHash, user.SecurityStamp) = (displayName, passwordHash, NewStamp());
                await db.CancelTokensAsync(user.Id, UserTokenPurpose.VerifyEmail, now, ct);
            }
            var (token, hash) = OpaqueToken.Create();
            db.Add(new UserToken { UserId = user.Id, Purpose = UserTokenPurpose.VerifyEmail, TokenHash = hash, ExpiresAt = now + TokenLifetime });
            // In the fragment, so that the token does not reach server logs or referrer headers.
            email = emails.Compose(address, "Verify your email address",
                $"Verify your address to finish registration. The link works once, for 24 hours:\n\n{webApp.Value.PageUrl("verify-email")}#token={token}\n\n"
                + "If you did not register, do not open the link.", now + TokenLifetime);
        }
        else
        {
            email = emails.Compose(address, "You already have an account",
                $"Someone tried to register with this address, which already has an account.\n\nSign in: {webApp.Value.PageUrl("login")}\n\n"
                + "If this was not you, you can ignore this email.");
        }
        db.AddMessage(null, client.CorrelationId, email);
        db.Add(AuthEvents.Create(AuthEventType.RegistrationRequested, client, now, user.Id, emailHash));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task VerifyEmailAsync(string token, string password, ClientInfo client, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = OpaqueToken.Hash(token);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await (from t in db.Set<UserToken>()
                          join u in db.Set<User>() on t.UserId equals u.Id
                          where t.TokenHash == hash && t.Purpose == UserTokenPurpose.VerifyEmail && t.UsedAt == null && t.ExpiresAt > now
                          select u).SingleOrDefaultAsync(ct);
        if (user is null) throw InvalidLink();
        // Checked before the link is used up, so that a typing mistake does not cost the link.
        if (user.PasswordHash is null || hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            throw new ValidationException("password", "This is not the password of the latest registration for this address. Enter the password you chose; if you did not register last, register again.");
        if (!await db.UseTokenAsync(hash, UserTokenPurpose.VerifyEmail, now, ct)) throw InvalidLink();

        user.EmailVerifiedAt = now;
        if (user.Status == UserStatus.Pending) user.Status = UserStatus.Active;
        db.Add(AuthEvents.Create(AuthEventType.EmailVerified, client, now, user.Id));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static ValidationException InvalidLink() =>
        new("token", "The link is not valid or has expired. Register again to get a new one.");

    private static string NewStamp() => Guid.NewGuid().ToString("N");
}

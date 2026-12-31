using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

/// <summary>A user as platform operators see it. No password, token or MFA secret.</summary>
/// <param name="LockedUntil">Lock of the whole account, if it is still running.</param>
/// <param name="LockedAddresses">Client addresses that are locked out of the account now.</param>
public sealed record PlatformUser(
    Guid Id, string Email, string DisplayName, UserStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? EmailVerifiedAt,
    bool MfaEnabled, DateTimeOffset? LockedUntil, int LockedAddresses, DateTimeOffset? LastSignInAt, bool PlatformOperator);

public sealed record PlatformActivity(
    Guid Id, DateTimeOffset OccurredAt, Guid? ActorId, string? ActorEmail, PlatformAction Action, Guid? TargetUserId, string? TargetEmail,
    string Reason, string? Ip);

/// <summary>User administration for platform operators (CL-21). Callers check <see cref="Contracts.IPlatformAccess"/> first.</summary>
public interface IPlatformUserService
{
    /// <param name="search">Part of the email address or name.</param>
    Task<Page<PlatformUser>> ListAsync(string? search, UserStatus? status, int limit, Cursor? after, CancellationToken ct);

    /// <summary>Signs the user out everywhere and stops every further sign-in. Not for oneself or another operator.</summary>
    Task DisableAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct);

    /// <summary>Undoes <see cref="DisableAsync"/>. A user who never confirmed the email address goes back to pending.</summary>
    Task EnableAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct);

    /// <summary>Ends the locks of the account and of every address.</summary>
    Task UnlockAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct);

    /// <summary>Signs the user out on every device. Not for oneself: use the session list for that.</summary>
    Task EndSessionsAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct);

    /// <summary>
    /// For a user who lost the authenticator and the recovery codes: removes MFA and signs them out everywhere. They sign
    /// in with their password and set MFA up again; until then privileged roles have no permissions. The operator must
    /// have checked who is asking. Not for another operator.
    /// </summary>
    Task ResetMfaAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct);

    Task<Page<PlatformActivity>> ActivityAsync(int limit, Cursor? after, CancellationToken ct);
}

public sealed class PlatformUserService(AuthDbContext db, IEmailComposer emails, TimeProvider time) : IPlatformUserService
{
    public async Task<Page<PlatformUser>> ListAsync(string? search, UserStatus? status, int limit, Cursor? after, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var users = db.Set<User>().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            users = users.Where(u => EF.Functions.ILike(u.Email, pattern, "\\") || EF.Functions.ILike(u.DisplayName, pattern, "\\"));
        }
        if (status is not null) users = users.Where(u => u.Status == status);

        var page = await users.ToPageAsync(after, limit, ct);
        var ids = page.Items.Select(u => u.Id).ToList();
        var mfa = await db.Set<UserMfaMethod>().Where(m => ids.Contains(m.UserId) && m.SecretEnc != null).Select(m => m.UserId).ToListAsync(ct);
        var operators = await db.Set<PlatformOperator>().Where(o => ids.Contains(o.UserId)).Select(o => o.UserId).ToListAsync(ct);
        var locks = await db.Set<SignInFailure>().Where(f => ids.Contains(f.UserId) && f.LockedUntil > now)
            .GroupBy(f => f.UserId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var lastSignIn = await db.Set<UserSession>().Where(s => ids.Contains(s.UserId))
            .GroupBy(s => s.UserId).Select(g => new { g.Key, Last = g.Max(s => s.CreatedAt) }).ToDictionaryAsync(g => g.Key, g => g.Last, ct);
        return page.Map(u => new PlatformUser(
            u.Id, u.Email, u.DisplayName, u.Status, u.CreatedAt, u.EmailVerifiedAt, mfa.Contains(u.Id), u.LockedUntil > now ? u.LockedUntil : null,
            locks.GetValueOrDefault(u.Id), lastSignIn.TryGetValue(u.Id, out var last) ? last : null, operators.Contains(u.Id)));
    }

    public Task DisableAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct) =>
        ChangeAsync(operatorId, userId, PlatformAction.UserDisabled, reason, client, async (user, now) =>
        {
            if (user.Status == UserStatus.Disabled) throw new ConflictException("The account is already disabled.", "already_disabled");
            if (await db.Set<PlatformOperator>().AnyAsync(o => o.UserId == userId, ct))
                throw new ConflictException("Platform operators cannot be disabled here. Revoke the operator right first.", "target_is_operator");
            user.Status = UserStatus.Disabled;
            await EndAllSessionsAsync(userId, now);
            db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Your protectZ account was disabled",
                "The protectZ team disabled your account and signed it out on every device. If you think this is a mistake, reply to your "
                + "contact at protectZ."));
        }, ct);

    public Task EnableAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct) =>
        ChangeAsync(operatorId, userId, PlatformAction.UserEnabled, reason, client, (user, _) =>
        {
            if (user.Status != UserStatus.Disabled) throw new ConflictException("Only a disabled account can be enabled.", "not_disabled");
            user.Status = user.EmailVerifiedAt is null ? UserStatus.Pending : UserStatus.Active;
            if (user.Status == UserStatus.Active)
                db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Your protectZ account was enabled",
                    "The protectZ team enabled your account again. You can sign in."));
            return Task.CompletedTask;
        }, ct);

    public Task UnlockAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct) =>
        ChangeAsync(operatorId, userId, PlatformAction.UserUnlocked, reason, client, (user, _) => db.ClearFailuresAsync(user, client: null, ct), ct);

    public Task EndSessionsAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct) =>
        ChangeAsync(operatorId, userId, PlatformAction.SessionsEnded, reason, client, (_, now) => EndAllSessionsAsync(userId, now), ct);

    public Task ResetMfaAsync(Guid operatorId, Guid userId, string reason, ClientInfo client, CancellationToken ct) =>
        ChangeAsync(operatorId, userId, PlatformAction.MfaReset, reason, client, async (user, now) =>
        {
            if (await db.Set<PlatformOperator>().AnyAsync(o => o.UserId == userId, ct))
                throw new ConflictException("The second factor of a platform operator cannot be reset here. Revoke the operator right first.", "target_is_operator");
            if (!await db.Set<UserMfaMethod>().AnyAsync(m => m.UserId == userId && m.SecretEnc != null, ct))
                throw new ConflictException("This account has no two-step sign-in.", "mfa_not_enabled");
            await db.RemoveMfaAsync(userId, now, ct);
            await EndAllSessionsAsync(userId, now);
            db.Add(AuthEvents.Create(AuthEventType.MfaReset, client, now, userId));
            db.AddMessage(null, client.CorrelationId, emails.Compose(user.Email, "Two-step sign-in was reset",
                "The protectZ team removed two-step sign-in from your account at your request and signed it out on every device. Sign in with your "
                + "password and set it up again.\n\nIf you did not ask for this, reset your password now and contact the protectZ team."));
        }, ct);

    public async Task<Page<PlatformActivity>> ActivityAsync(int limit, Cursor? after, CancellationToken ct)
    {
        var page = await db.Set<PlatformAuditEvent>().ToPageAsync(after, limit, ct);
        var ids = page.Items.SelectMany(e => new[] { e.ActorId, e.TargetUserId }).OfType<Guid>().Distinct().ToList();
        var names = await db.Set<User>().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email, ct);
        string? Email(Guid? id) => id is { } value && names.TryGetValue(value, out var email) ? email : null;
        return page.Map(e => new PlatformActivity(
            e.Id, e.OccurredAt, e.ActorId, Email(e.ActorId), e.Action, e.TargetUserId, Email(e.TargetUserId), e.Reason, e.Ip?.ToString()));
    }

    /// <summary>Locks the user's row, applies the change and records it, in one transaction.</summary>
    private async Task ChangeAsync(
        Guid operatorId, Guid userId, PlatformAction action, string reason, ClientInfo client, Func<User, DateTimeOffset, Task> change, CancellationToken ct)
    {
        if (userId == operatorId) throw new ConflictException("Operators cannot change their own account here.", "cannot_change_self");
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Set<User>().AnyAsync(u => u.Id == userId, ct)) throw new NotFoundException("No such user.");
        var user = await db.LockUserAsync(userId, ct);
        await change(user, now);
        db.Add(new PlatformAuditEvent
        {
            ActorId = operatorId, Action = action, TargetUserId = userId, Reason = reason.Trim(), Ip = client.Ip,
            CorrelationId = client.CorrelationId, OccurredAt = now,
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private Task<int> EndAllSessionsAsync(Guid userId, DateTimeOffset now) =>
        db.Set<UserSession>().Where(s => s.UserId == userId && s.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now));
}

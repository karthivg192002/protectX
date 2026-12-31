using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity.Contracts;

public sealed class UserQuotaOptions
{
    public int OrganizationsPerDay { get; set; } = 5;
    public int InvitationsPerHour { get; set; } = 50;
}

/// <summary>
/// Limits per user across all their organizations (review finding R6): otherwise one account could create many
/// organizations and send the hourly invitations of each. Uses are counted in the security history.
/// </summary>
public interface IUserQuota
{
    /// <summary>Counts one new organization, also if creating it fails afterwards.</summary>
    /// <exception cref="TooManyRequestsException">The user has reached the limit.</exception>
    Task UseOrganizationAsync(Actor actor, CancellationToken ct);

    /// <summary>Counts one invitation, also if sending it fails afterwards.</summary>
    /// <exception cref="TooManyRequestsException">The user has reached the limit.</exception>
    Task UseInvitationAsync(Actor actor, CancellationToken ct);
}

public sealed class UserQuota(AuthDbContext db, IOptions<UserQuotaOptions> options, TimeProvider time) : IUserQuota
{
    public Task UseOrganizationAsync(Actor actor, CancellationToken ct) =>
        UseAsync(actor, AuthEventType.OrganizationCreated, TimeSpan.FromDays(1), options.Value.OrganizationsPerDay, "organization_limit",
            limit => $"You can create {limit} organizations per day.", ct);

    public Task UseInvitationAsync(Actor actor, CancellationToken ct) =>
        UseAsync(actor, AuthEventType.InvitationSent, TimeSpan.FromHours(1), options.Value.InvitationsPerHour, "invitation_limit",
            limit => $"You can send {limit} invitations per hour.", ct);

    private async Task UseAsync(
        Actor actor, AuthEventType use, TimeSpan window, int limit, string code, Func<string, string> message, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var since = now - window;
        var key = $"user_quota:{actor.UserId}";
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Simultaneous requests of one user wait here. Not a lock on the user's row, which could conflict with the caller's own transaction.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var used = await db.Set<AuthEvent>().Where(e => e.UserId == actor.UserId && e.Event == use && e.OccurredAt > since)
            .OrderByDescending(e => e.OccurredAt).Select(e => e.OccurredAt).Take(limit).ToListAsync(ct);
        if (used.Count >= limit)
            throw new TooManyRequestsException(message(limit.ToString(CultureInfo.InvariantCulture)), code, used[^1] + window - now);
        db.Add(new AuthEvent { UserId = actor.UserId, Event = use, CorrelationId = actor.CorrelationId, OccurredAt = now });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

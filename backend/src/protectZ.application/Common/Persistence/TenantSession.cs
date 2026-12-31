using Microsoft.EntityFrameworkCore;

namespace protectZ.application.Common.Persistence;

/// <summary>
/// The only way to reach tenant data. Requests of a user go through IOrganizationSession of the Organizations module,
/// which also checks membership and permission.
/// </summary>
public interface ITenantSession
{
    /// <summary>
    /// Runs <paramref name="work"/> in one transaction limited to one organization, and commits if it succeeds.
    /// The caller must have verified that the user is an active member of <paramref name="organizationId"/>.
    /// </summary>
    Task<T> RunAsync<T>(Guid organizationId, Func<ProtectZDbContext, CancellationToken, Task<T>> work, CancellationToken ct = default);
}

public sealed class TenantSession(ProtectZDbContext db) : ITenantSession
{
    public async Task<T> RunAsync<T>(
        Guid organizationId, Func<ProtectZDbContext, CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("An organization is required.", nameof(organizationId));
        if (db.CurrentOrganizationId is not null) throw new InvalidOperationException("A tenant session is already active.");

        // Entities loaded for another tenant must not be visible to, or saved by, this session.
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.CurrentOrganizationId = organizationId;
        try
        {
            // "true" makes the setting end with the transaction, so a pooled connection cannot carry it over.
            await db.Database.ExecuteSqlAsync($"select set_config('app.tenant_id', {organizationId.ToString()}, true)", ct);
            var result = await work(db, ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        finally
        {
            db.CurrentOrganizationId = null;
            db.ChangeTracker.Clear();
        }
    }
}

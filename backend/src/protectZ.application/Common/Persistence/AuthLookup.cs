using Microsoft.EntityFrameworkCore;

namespace protectZ.application.Common.Persistence;

/// <summary>
/// Reads across organizations, before one is chosen. Row-level security limits them to one user's own memberships and
/// organizations, or to the one invitation whose token hash is known. Tenant filters of the model must be ignored.
/// </summary>
public interface IAuthLookup
{
    Task<T> ForUserAsync<T>(Guid userId, Func<AuthDbContext, CancellationToken, Task<T>> read, CancellationToken ct);

    Task<T> ForInvitationAsync<T>(byte[] tokenHash, Func<AuthDbContext, CancellationToken, Task<T>> read, CancellationToken ct);
}

public sealed class AuthLookup(AuthDbContext db) : IAuthLookup
{
    public Task<T> ForUserAsync<T>(Guid userId, Func<AuthDbContext, CancellationToken, Task<T>> read, CancellationToken ct) =>
        RunAsync("app.user_id", userId.ToString(), read, ct);

    public Task<T> ForInvitationAsync<T>(byte[] tokenHash, Func<AuthDbContext, CancellationToken, Task<T>> read, CancellationToken ct) =>
        RunAsync("app.invitation_token_hash", Convert.ToHexString(tokenHash), read, ct);

    private async Task<T> RunAsync<T>(string setting, string value, Func<AuthDbContext, CancellationToken, Task<T>> read, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"select set_config({setting}, {value}, true)", ct);
        var result = await read(db, ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

/// <summary>
/// Deletes sign-in data that has no further use. Several instances can run it at once. The security history
/// (auth_events) stays: how long to keep it is an open decision (CL-10).
/// </summary>
public sealed partial class IdentityCleanup(IServiceScopeFactory scopes, TimeProvider time, ILogger<IdentityCleanup> logger) : BackgroundService
{
    /// <summary>For links and MFA challenges, after they expired.</summary>
    public static readonly TimeSpan TokenRetention = TimeSpan.FromDays(7);

    /// <summary>After a session ended. Operators see the last sign-in from it, so it is kept for a while.</summary>
    public static readonly TimeSpan SessionRetention = TimeSpan.FromDays(90);

    /// <summary>Much longer than the windows and locks of <see cref="Lockout"/>.</summary>
    public static readonly TimeSpan FailureRetention = TimeSpan.FromDays(1);

    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <returns>How many rows were deleted, without the refresh tokens that go with their sessions.</returns>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var now = time.GetUtcNow();
        var (tokens, sessions, failures) = (now - TokenRetention, now - SessionRetention, now - FailureRetention);
        return await db.Set<UserToken>().Where(t => t.ExpiresAt < tokens).ExecuteDeleteAsync(ct)
            + await db.Set<UserSession>().Where(s => s.ExpiresAt < sessions || s.RevokedAt < sessions).ExecuteDeleteAsync(ct)
            + await db.Set<SignInFailure>().Where(f => f.WindowStartedAt < failures && (f.LockedUntil == null || f.LockedUntil < now)).ExecuteDeleteAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var deleted = await RunOnceAsync(stoppingToken);
                if (deleted > 0) LogDeleted(deleted);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested) { LogFailed(e); }
            catch (Exception) { return; }
            await Task.Delay(Interval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Rows} expired tokens, sessions and failure counters")]
    private partial void LogDeleted(int rows);

    [LoggerMessage(Level = LogLevel.Error, Message = "Expired sign-in data could not be deleted; trying again in an hour")]
    private partial void LogFailed(Exception exception);
}

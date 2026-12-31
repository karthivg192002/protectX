using System.Globalization;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

/// <summary>
/// Grants and revokes the platform operator right (CL-21). Only from the command line, with the migrator's database
/// login: sm_auth, which the API uses, cannot write platform_operators, so no API request can make an operator.
/// </summary>
public static class PlatformOperatorCommand
{
    public const string Usage = "Usage: platform-operator grant|revoke|list [email], with ConnectionStrings:Migrator configured.";

    /// <returns>What happened, for the console.</returns>
    public static async Task<string> RunAsync(string migratorConnection, string action, string? email, CancellationToken ct)
    {
        await using var db = new ProtectZDbContext(DatabaseNaming.Options<ProtectZDbContext>(migratorConnection));
        if (action == "list")
        {
            var rows = await (from o in db.Set<PlatformOperator>() join u in db.Set<User>() on o.UserId equals u.Id
                              orderby u.Email select new { u.Email, o.CreatedAt }).ToListAsync(ct);
            return rows.Count == 0 ? "No platform operators."
                : string.Join(Environment.NewLine, rows.Select(r => $"{r.Email}  (since {r.CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})"));
        }
        if (action is not ("grant" or "revoke") || string.IsNullOrWhiteSpace(email)) throw new ArgumentException(Usage);

        var address = email.Trim();
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == address, ct)
            ?? throw new InvalidOperationException($"No account for {address}. Register it first.");
        var current = await db.Set<PlatformOperator>().SingleOrDefaultAsync(o => o.UserId == user.Id, ct);
        var correlation = $"cli-{Guid.CreateVersion7():N}";
        if (action == "grant")
        {
            if (user.Status != UserStatus.Active) throw new InvalidOperationException($"{address} is {user.Status.ToString().ToLowerInvariant()}, not active.");
            if (current is not null) return $"{address} is already a platform operator.";
            db.Add(new PlatformOperator { UserId = user.Id });
        }
        else
        {
            if (current is null) return $"{address} is not a platform operator.";
            db.Remove(current);
        }
        db.Add(new PlatformAuditEvent
        {
            Action = action == "grant" ? PlatformAction.OperatorGranted : PlatformAction.OperatorRevoked, TargetUserId = user.Id,
            Reason = "Command line", CorrelationId = correlation, OccurredAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        var mfa = await db.Set<UserMfaMethod>().AnyAsync(m => m.UserId == user.Id && m.SecretEnc != null, ct);
        return action == "revoke" ? $"{address} is no longer a platform operator."
            : $"{address} is now a platform operator." + (mfa ? "" : " Platform pages need two-step sign-in: set it up under Account security, then sign in again.");
    }
}

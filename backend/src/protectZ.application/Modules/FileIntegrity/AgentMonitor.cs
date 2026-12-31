using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.application.Modules.FileIntegrity;

/// <summary>
/// Finds agents that stopped reporting, and deletes processed batches. It works through the organizations one at a time,
/// each in its own tenant session. Several instances can run at once: only one of them changes an agent to silent.
/// </summary>
public sealed partial class AgentMonitor(IServiceScopeFactory scopes, TimeProvider time, ILogger<AgentMonitor> logger) : BackgroundService
{
    /// <summary>Five missed heartbeats.</summary>
    public static readonly TimeSpan SilentAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan BatchRetention = TimeSpan.FromDays(7);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <returns>How many agents became silent.</returns>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> organizations;
        await using (var scope = scopes.CreateAsyncScope())
            organizations = await scope.ServiceProvider.GetRequiredService<IOrganizationList>().ActiveAsync(ct);
        var silent = 0;
        foreach (var organizationId in organizations)
        {
            await using var scope = scopes.CreateAsyncScope();
            silent += await scope.ServiceProvider.GetRequiredService<ITenantSession>().RunAsync(organizationId, CheckAsync, ct);
        }
        return silent;
    }

    private async Task<int> CheckAsync(ProtectZDbContext db, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var (deadline, old) = (now - SilentAfter, now - BatchRetention);
        await db.Set<AgentEventBatch>().Where(b => b.ProcessedAt < old).ExecuteDeleteAsync(ct);
        var count = 0;
        foreach (var agent in await db.Set<Agent>().Where(a => a.Status == AgentStatus.Active && a.LastHeartbeatAt < deadline).ToListAsync(ct))
        {
            // A heartbeat or another instance may have been faster.
            var changed = await db.Set<Agent>().Where(a => a.Id == agent.Id && a.Status == AgentStatus.Active && a.LastHeartbeatAt < deadline)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AgentStatus.Silent), ct);
            if (changed == 0) continue;
            var correlationId = $"monitor-{Guid.CreateVersion7():N}";
            db.AddMessage(agent.OrganizationId, correlationId, new AgentSilent(agent.Id, agent.LastHeartbeatAt!.Value));
            db.Entry(agent).State = EntityState.Detached;
            await AgentIngress.SignalAsync(db, agent, correlationId, "agent.silent", new { lastHeartbeatAt = agent.LastHeartbeatAt }, ct);
            count++;
        }
        return count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // First the pause: after a restart of the API, agents get the time to report again.
            await Task.Delay(Interval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (stoppingToken.IsCancellationRequested) return;
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested) { LogFailed(e); }
            catch (Exception) { return; }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Agents could not be checked; trying again in a minute")]
    private partial void LogFailed(Exception exception);
}

using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Assets.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.FileIntegrity;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.FileIntegrity;

public sealed record AgentInfo(Agent Agent, string AssetName, IReadOnlyList<MonitoredDirectory> Directories);

/// <param name="Token">Shown once.</param>
public sealed record NewEnrollmentToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Agents and the directories they watch. Changing them needs baseline.approve, because it decides what is noticed.</summary>
public interface IAgentService
{
    /// <exception cref="ValidationException">The asset is not an active server.</exception>
    Task<NewEnrollmentToken> CreateTokenAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct);

    /// <summary>Newest first.</summary>
    Task<Page<AgentInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct);

    Task<AgentInfo> GetAsync(Guid organizationId, Actor actor, Guid agentId, CancellationToken ct);

    /// <summary>The agent is refused from its next request on. What it reported stays.</summary>
    Task RevokeAsync(Guid organizationId, Actor actor, Guid agentId, CancellationToken ct);

    Task<MonitoredDirectory> AddDirectoryAsync(
        Guid organizationId, Actor actor, Guid agentId, string path, IReadOnlyList<string> exclude, IReadOnlyList<string> changing, CancellationToken ct);

    /// <summary>Null keeps the current value.</summary>
    Task<MonitoredDirectory> UpdateDirectoryAsync(
        Guid organizationId, Actor actor, Guid directoryId, IReadOnlyList<string>? exclude, IReadOnlyList<string>? changing, bool? enabled, CancellationToken ct);
}

public sealed class AgentService(IOrganizationSession organizations, IAssetDirectory assets, TimeProvider time) : IAgentService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);
    private const int MaxPatterns = 50;
    private const int MaxPatternLength = 200;

    public Task<NewEnrollmentToken> CreateTokenAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            if (!await assets.IsActiveServerAsync(scope.Db, assetId, token))
                throw new ValidationException("assetId", "Choose an active asset of type server.");
            var now = time.GetUtcNow();
            // The organization is needed to find the tenant before anything is known about the caller. It is no secret.
            var secret = $"{organizationId:N}.{OpaqueToken.Create().Value}";
            // Only the newest token works, so that one that was mislaid is off.
            await scope.Db.Set<AgentEnrollmentToken>().Where(t => t.AssetId == assetId && t.UsedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, now), token);
            var created = new AgentEnrollmentToken
            {
                OrganizationId = organizationId, AssetId = assetId, TokenHash = OpaqueToken.Hash(secret), CreatedBy = actor.UserId, ExpiresAt = now + TokenLifetime,
            };
            scope.Db.Add(created);
            await scope.Db.SaveChangesAsync(token);
            scope.Audit("agent.token_created", "asset", assetId, new { });
            return new NewEnrollmentToken(secret, created.ExpiresAt);
        }, ct);

    public Task<Page<AgentInfo>> ListAsync(Guid organizationId, Actor actor, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var page = await scope.Db.Set<Agent>().ToPageAsync(after, limit, token);
            var infos = await DescribeAsync(scope.Db, page.Items, token);
            return new Page<AgentInfo>(infos, page.NextCursor);
        }, ct);

    public Task<AgentInfo> GetAsync(Guid organizationId, Actor actor, Guid agentId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
            (await DescribeAsync(scope.Db, [await FindAsync(scope.Db, agentId, token)], token))[0], ct);

    public Task RevokeAsync(Guid organizationId, Actor actor, Guid agentId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            var agent = await LockAsync(scope.Db, agentId, token);
            if (agent.Status == AgentStatus.Revoked) return false;
            agent.Status = AgentStatus.Revoked;
            await AgentIngress.RevokeCertificatesAsync(scope.Db, agentId, time.GetUtcNow(), token);
            await scope.Db.SaveChangesAsync(token);
            scope.Audit("agent.revoked", "agent", agentId, new { });
            return true;
        }, ct);

    public Task<MonitoredDirectory> AddDirectoryAsync(
        Guid organizationId, Actor actor, Guid agentId, string path, IReadOnlyList<string> exclude, IReadOnlyList<string> changing, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            var agent = await LockAsync(scope.Db, agentId, token);
            if (agent.Status == AgentStatus.Revoked) throw new ConflictException("The agent is revoked. Enrol it again first.", "agent_revoked");
            var clean = CleanPath(agent.Platform, path);
            var current = await scope.Db.Set<MonitoredDirectory>().Where(d => d.AgentId == agentId).Select(d => d.Path).ToListAsync(token);
            var comparison = agent.Platform == AgentPlatform.Windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (current.Any(p => string.Equals(p, clean, comparison))) throw new ConflictException("This directory is monitored already.", "duplicate_directory");
            if (current.Count >= MonitoredDirectory.MaxPerAgent)
                throw new ConflictException($"An agent can monitor at most {MonitoredDirectory.MaxPerAgent} directories.", "too_many_directories");
            var directory = new MonitoredDirectory
            {
                OrganizationId = organizationId, AgentId = agentId, Path = clean, Exclude = Patterns(exclude, "exclude"), Changing = Patterns(changing, "changing"),
            };
            scope.Db.Add(directory);
            agent.ConfigVersion++;
            await scope.Db.SaveChangesAsync(token);
            scope.Audit("directory.added", "directory", directory.Id, new { agentId });
            return directory;
        }, ct);

    public Task<MonitoredDirectory> UpdateDirectoryAsync(
        Guid organizationId, Actor actor, Guid directoryId, IReadOnlyList<string>? exclude, IReadOnlyList<string>? changing, bool? enabled, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.BaselineApprove, async (scope, token) =>
        {
            var agentId = await scope.Db.Set<MonitoredDirectory>().Where(d => d.Id == directoryId).Select(d => (Guid?)d.AgentId).SingleOrDefaultAsync(token)
                ?? throw new NotFoundException("No such directory.");
            var agent = await LockAsync(scope.Db, agentId, token);
            var directory = await scope.Db.Set<MonitoredDirectory>().SingleAsync(d => d.Id == directoryId, token);
            var fields = new List<string>();
            if (exclude is not null && Patterns(exclude, "exclude") is var newExclude && !newExclude.SequenceEqual(directory.Exclude))
            {
                directory.Exclude = newExclude;
                fields.Add("exclude");
            }
            if (changing is not null && Patterns(changing, "changing") is var newChanging && !newChanging.SequenceEqual(directory.Changing))
            {
                directory.Changing = newChanging;
                fields.Add("changing");
            }
            if (enabled is { } on && on != directory.Enabled)
            {
                (directory.Enabled, directory.Status, directory.StatusDetail) = (on, DirectoryStatus.Pending, null);
                fields.Add("enabled");
            }
            if (fields.Count == 0) return directory;
            agent.ConfigVersion++;
            await scope.Db.SaveChangesAsync(token);
            // The patterns are written out, because leaving files out is how a change could be hidden.
            scope.Audit("directory.changed", "directory", directoryId, new { fields, directory.Exclude, directory.Changing, directory.Enabled });
            return directory;
        }, ct);

    private static async Task<Agent> FindAsync(ProtectZDbContext db, Guid agentId, CancellationToken ct) =>
        await db.Set<Agent>().SingleOrDefaultAsync(a => a.Id == agentId, ct) ?? throw new NotFoundException("No such agent.");

    private static async Task<Agent> LockAsync(ProtectZDbContext db, Guid agentId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM public.agents WHERE id = {agentId} FOR NO KEY UPDATE", ct);
        return await FindAsync(db, agentId, ct);
    }

    private async Task<IReadOnlyList<AgentInfo>> DescribeAsync(ProtectZDbContext db, IReadOnlyList<Agent> agents, CancellationToken ct)
    {
        var ids = agents.Select(a => a.Id).ToList();
        var directories = (await db.Set<MonitoredDirectory>().AsNoTracking().Where(d => ids.Contains(d.AgentId)).OrderBy(d => d.Path).ToListAsync(ct)).ToLookup(d => d.AgentId);
        var names = await assets.NamesAsync(db, [.. agents.Select(a => a.AssetId)], ct);
        return [.. agents.Select(a => new AgentInfo(a, names.GetValueOrDefault(a.AssetId, a.HostName), [.. directories[a.Id]]))];
    }

    /// <summary>Absolute, without "..", in one form, so that the same directory is not added twice.</summary>
    private static string CleanPath(AgentPlatform platform, string path)
    {
        path = path.Trim();
        var windows = platform == AgentPlatform.Windows;
        if (windows) path = path.Replace('/', '\\');
        var separator = windows ? '\\' : '/';
        var absolute = windows ? path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' : path.StartsWith('/');
        var parts = path.Split(separator, StringSplitOptions.RemoveEmptyEntries);
        if (!absolute || parts.Any(p => p is "." or ".."))
            throw new ValidationException("path", windows ? @"Enter a full path such as C:\inetpub\wwwroot." : "Enter a full path such as /var/www/html.");
        if (windows) parts[0] = parts[0].ToUpperInvariant();
        if (parts.Length < (windows ? 2 : 1)) throw new ValidationException("path", "Choose a directory, not the whole disk.");
        return (windows ? "" : "/") + string.Join(separator, parts);
    }

    private static List<string> Patterns(IReadOnlyList<string> patterns, string field)
    {
        var clean = patterns.Select(p => (p ?? "").Trim().Replace('\\', '/').TrimStart('/')).Distinct().ToList();
        return clean.Count <= MaxPatterns && clean.All(p => p.Length is > 0 and <= MaxPatternLength && !p.Any(char.IsControl))
            ? clean : throw new ValidationException(field, $"Use at most {MaxPatterns} patterns of 1 to {MaxPatternLength} characters, such as cache/**.");
    }
}

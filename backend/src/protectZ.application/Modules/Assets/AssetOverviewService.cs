using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.Assets;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Assets;

public sealed record TagUsage(string Name, int Assets);

public sealed record AssetCount<T>(T Value, int Count);

public sealed record RecentAssetChange(
    Guid Id, DateTimeOffset CreatedAt, AssetAction Action, Guid AssetId, string AssetName, AssetType AssetType, Guid? ActorId, string? ActorName);

/// <summary>
/// Figures of the dashboard (FR-ASSET-006). Each one is a count of stored rows of the organization, so an empty
/// organization gets zeros and empty lists, never examples. The distributions count active assets only.
/// </summary>
public sealed record AssetSummary(
    DateTimeOffset GeneratedAt,
    int Active,
    int Archived,
    IReadOnlyList<AssetCount<AssetType>> ByType,
    IReadOnlyList<AssetCount<short>> ByCriticality,
    IReadOnlyList<AssetCount<AssetClassification?>> ByClassification,
    IReadOnlyList<TagUsage> TopTags,
    IReadOnlyList<RecentAssetChange> RecentChanges);

public interface IAssetOverviewService
{
    /// <summary>Tags on at least one asset, archived ones included, by name.</summary>
    /// <param name="organizationId">Organization.</param>
    /// <param name="actor">Signed-in user.</param>
    /// <param name="search">Part of the name, or null for all.</param>
    /// <param name="limit">At most this many.</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyList<TagUsage>> TagsAsync(Guid organizationId, Actor actor, string? search, int limit, CancellationToken ct);

    Task<AssetSummary> SummaryAsync(Guid organizationId, Actor actor, CancellationToken ct);
}

public sealed class AssetOverviewService(IOrganizationSession organizations, IUserDirectory users, TimeProvider time) : IAssetOverviewService
{
    public const int TopTagCount = 10;
    public const int RecentChangeCount = 10;

    public Task<IReadOnlyList<TagUsage>> TagsAsync(Guid organizationId, Actor actor, string? search, int limit, CancellationToken ct) =>
        organizations.RunAsync<IReadOnlyList<TagUsage>>(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var db = scope.Db;
            var tags = db.Set<AssetTag>().AsQueryable();
            if (search?.Trim() is { Length: > 0 } text)
            {
                // Tags are stored in their normal form, so the search uses it too.
                var pattern = $"%{AssetIdentifier.NormalizeTag(text).Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
                tags = tags.Where(t => EF.Functions.Like(t.Name, pattern, "\\"));
            }
            return await tags
                .Select(t => new { t.Name, Assets = db.Set<AssetTagMapping>().Count(m => m.TagId == t.Id) })
                .Where(t => t.Assets > 0)
                .OrderBy(t => t.Name).Take(limit)
                .Select(t => new TagUsage(t.Name, t.Assets))
                .ToListAsync(token);
        }, ct);

    public Task<AssetSummary> SummaryAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var db = scope.Db;
            var assets = db.Set<Asset>().AsNoTracking();
            var active = assets.Where(a => a.Status == AssetStatus.Active);

            var statuses = await assets.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(token);
            var byType = await active.GroupBy(a => a.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(token);
            var byCriticality = await active.GroupBy(a => a.Criticality).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(token);
            var byClassification = await active.GroupBy(a => a.Classification).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(token);
            var topTags = await (
                    from m in db.Set<AssetTagMapping>()
                    join t in db.Set<AssetTag>() on m.TagId equals t.Id
                    join a in active on m.AssetId equals a.Id
                    group m by t.Name into g
                    select new { Name = g.Key, Count = g.Count() })
                .OrderByDescending(t => t.Count).ThenBy(t => t.Name).Take(TopTagCount).ToListAsync(token);
            var recent = await (
                    from h in db.Set<AssetHistory>()
                    join a in assets on h.AssetId equals a.Id
                    orderby h.CreatedAt descending, h.Id descending
                    select new { h.Id, h.CreatedAt, h.Action, h.AssetId, a.Name, a.Type, h.ActorId })
                .Take(RecentChangeCount).ToListAsync(token);
            var names = await users.GetAsync([.. recent.Select(r => r.ActorId).OfType<Guid>().Distinct()], token);

            int Count(AssetStatus status) => statuses.SingleOrDefault(s => s.Key == status)?.Count ?? 0;
            return new AssetSummary(
                time.GetUtcNow(),
                Count(AssetStatus.Active),
                Count(AssetStatus.Archived),
                [.. Enum.GetValues<AssetType>().Select(t => new AssetCount<AssetType>(t, byType.SingleOrDefault(c => c.Key == t)?.Count ?? 0))],
                [.. Enumerable.Range(1, 5).Select(c => (short)c)
                    .Select(c => new AssetCount<short>(c, byCriticality.SingleOrDefault(x => x.Key == c)?.Count ?? 0))],
                [.. Enum.GetValues<AssetClassification>().Select(c => (AssetClassification?)c).Append(null)
                    .Select(c => new AssetCount<AssetClassification?>(c, byClassification.SingleOrDefault(x => x.Key == c)?.Count ?? 0))],
                [.. topTags.Select(t => new TagUsage(t.Name, t.Count))],
                [.. recent.Select(r => new RecentAssetChange(r.Id, r.CreatedAt, r.Action, r.AssetId, r.Name, r.Type, r.ActorId,
                    r.ActorId is { } id && names.TryGetValue(id, out var user) ? user.DisplayName : null))]);
        }, ct);
}

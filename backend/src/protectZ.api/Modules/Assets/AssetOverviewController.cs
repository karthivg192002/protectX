using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Assets;

namespace protectZ.api.Modules.Assets;

public sealed record TagQuery([MaxLength(50), NoControlCharacters] string? Search, [Range(1, 100)] int? Limit);

public sealed record CountResponse(string? Value, int Count);

public sealed record CriticalityCountResponse(short Criticality, int Count);

public sealed record RecentAssetChangeResponse(
    Guid Id, DateTimeOffset CreatedAt, string Action, Guid AssetId, string AssetName, string AssetType, Guid? ActorId, string? ActorName);

/// <summary>Counts of stored data only. Distributions are of active assets and list every value, also with 0.</summary>
public sealed record DashboardSummaryResponse(
    DateTimeOffset GeneratedAt, int Active, int Archived, IReadOnlyList<CountResponse> ByType,
    IReadOnlyList<CriticalityCountResponse> ByCriticality, IReadOnlyList<CountResponse> ByClassification,
    IReadOnlyList<TagUsage> TopTags, IReadOnlyList<RecentAssetChangeResponse> RecentChanges)
{
    public static DashboardSummaryResponse From(AssetSummary s) => new(
        s.GeneratedAt, s.Active, s.Archived,
        [.. s.ByType.Select(c => new CountResponse(EnumText.ToText(c.Value), c.Count))],
        [.. s.ByCriticality.Select(c => new CriticalityCountResponse(c.Value, c.Count))],
        [.. s.ByClassification.Select(c => new CountResponse(c.Value is { } v ? EnumText.ToText(v) : null, c.Count))],
        s.TopTags,
        [.. s.RecentChanges.Select(r => new RecentAssetChangeResponse(
            r.Id, r.CreatedAt, EnumText.ToText(r.Action), r.AssetId, r.AssetName, EnumText.ToText(r.AssetType), r.ActorId, r.ActorName))]);
}

[ApiController]
public sealed class AssetOverviewController(IAssetOverviewService overview) : ControllerBase
{
    /// <summary>Tags that are on at least one asset, by name, for filters and suggestions.</summary>
    [HttpGet("api/v1/assets/tags")]
    public async Task<ListResponse<TagUsage>> Tags([OrganizationHeader] Guid organizationId, [FromQuery] TagQuery query, CancellationToken ct) =>
        new(await overview.TagsAsync(organizationId, HttpContext.Actor(), query.Search, query.Limit ?? 100, ct));

    [HttpGet("api/v1/dashboard/summary")]
    public async Task<DashboardSummaryResponse> Summary([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        DashboardSummaryResponse.From(await overview.SummaryAsync(organizationId, HttpContext.Actor(), ct));
}

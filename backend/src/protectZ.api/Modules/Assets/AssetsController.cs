using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Modules.Assets;

namespace protectZ.api.Modules.Assets;

[ApiController]
[Route("api/v1/assets")]
public sealed class AssetsController(IAssetService assets) : ControllerBase
{
    [HttpGet]
    public async Task<Page<AssetResponse>> List(
        [OrganizationHeader] Guid organizationId, [FromQuery] AssetQuery query, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await assets.ListAsync(organizationId, HttpContext.Actor(), query.ToFilter(), size, after, ct)).Map(AssetResponse.From);
    }

    [HttpPost]
    [ProducesResponseType<AssetResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register([OrganizationHeader] Guid organizationId, RegisterAssetRequest request, CancellationToken ct)
    {
        var created = WithETag(await assets.RegisterAsync(organizationId, HttpContext.Actor(), request.ToNewAsset(), ct));
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("{id:guid}")]
    public async Task<AssetResponse> Get([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct) =>
        WithETag(await assets.GetAsync(organizationId, HttpContext.Actor(), id, ct));

    [HttpPatch("{id:guid}")]
    public async Task<AssetResponse> Update([OrganizationHeader] Guid organizationId, Guid id, UpdateAssetRequest request, CancellationToken ct) =>
        WithETag(await assets.UpdateAsync(organizationId, HttpContext.Actor(), id, ExpectedVersion(), request.ToChange(), ct));

    [HttpPost("{id:guid}/archive")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct)
    {
        await assets.ArchiveAsync(organizationId, HttpContext.Actor(), id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/restore")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Restore([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct)
    {
        await assets.RestoreAsync(organizationId, HttpContext.Actor(), id, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/history")]
    public async Task<Page<AssetHistoryResponse>> History(
        [OrganizationHeader] Guid organizationId, Guid id, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await assets.HistoryAsync(organizationId, HttpContext.Actor(), id, size, after, ct)).Map(AssetHistoryResponse.From);
    }

    private AssetResponse WithETag(AssetInfo info)
    {
        Response.Headers.ETag = string.Create(CultureInfo.InvariantCulture, $"\"{info.Asset.Version}\"");
        return AssetResponse.From(info);
    }

    /// <summary>Null if the header is missing. Anything that is not one ETag of ours matches no version.</summary>
    private int? ExpectedVersion()
    {
        var header = Request.Headers.IfMatch.ToString();
        if (header.Length == 0) return null;
        return header is ['"', .. var version, '"'] && int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }
}

using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Assets;

namespace protectZ.application.Modules.Assets.Contracts;

/// <summary>What other modules may ask about assets. The database context must be that of a running tenant session.</summary>
public interface IAssetDirectory
{
    Task<bool> IsActiveServerAsync(ProtectZDbContext db, Guid assetId, CancellationToken ct);

    Task<Dictionary<Guid, string>> NamesAsync(ProtectZDbContext db, IReadOnlyCollection<Guid> assetIds, CancellationToken ct);
}

public sealed class AssetDirectory : IAssetDirectory
{
    public Task<bool> IsActiveServerAsync(ProtectZDbContext db, Guid assetId, CancellationToken ct) =>
        db.Set<Asset>().AnyAsync(a => a.Id == assetId && a.Type == AssetType.Server && a.Status == AssetStatus.Active, ct);

    public Task<Dictionary<Guid, string>> NamesAsync(ProtectZDbContext db, IReadOnlyCollection<Guid> assetIds, CancellationToken ct) =>
        db.Set<Asset>().Where(a => assetIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name, ct);
}

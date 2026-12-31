using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Assets.Contracts;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Assets;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Assets;

public sealed record AssetInfo(Asset Asset, IReadOnlyList<string> Tags);

public sealed record NewAsset(
    AssetType Type, string Name, string Identifier, short Criticality, AssetClassification? Classification, IReadOnlyList<string> Tags);

/// <summary>All values are optional and combined with "and". Search looks for a part of the name or identifier.</summary>
public sealed record AssetFilter(AssetType? Type, short? Criticality, AssetStatus? Status, string? Tag, string? Search);

/// <summary>Null keeps the current value. The classification can also be removed, so it has its own flag.</summary>
public sealed record AssetChange(
    string? Name, short? Criticality, bool SetClassification, AssetClassification? Classification, IReadOnlyList<string>? Tags);

public sealed record AssetHistoryInfo(AssetHistory Entry, string? ActorName);

public interface IAssetService
{
    Task<Page<AssetInfo>> ListAsync(Guid organizationId, Actor actor, AssetFilter filter, int limit, Cursor? after, CancellationToken ct);

    Task<AssetInfo> GetAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct);

    /// <exception cref="ConflictException">The organization already has this identifier for this type.</exception>
    Task<AssetInfo> RegisterAsync(Guid organizationId, Actor actor, NewAsset asset, CancellationToken ct);

    /// <param name="organizationId">Organization.</param>
    /// <param name="actor">Signed-in user.</param>
    /// <param name="assetId">Asset.</param>
    /// <param name="expectedVersion">The version the user has seen. Null if the client did not send it, which is refused.</param>
    /// <param name="change">New values.</param>
    /// <param name="ct">Cancellation.</param>
    Task<AssetInfo> UpdateAsync(Guid organizationId, Actor actor, Guid assetId, int? expectedVersion, AssetChange change, CancellationToken ct);

    /// <summary>Does nothing if it is already archived.</summary>
    Task ArchiveAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct);

    /// <summary>Does nothing if it is already active.</summary>
    Task RestoreAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct);

    /// <summary>Newest first.</summary>
    Task<Page<AssetHistoryInfo>> HistoryAsync(Guid organizationId, Actor actor, Guid assetId, int limit, Cursor? after, CancellationToken ct);
}

public sealed class AssetService(IOrganizationSession organizations, IUserDirectory users, TimeProvider time) : IAssetService
{
    private const int MaxTags = 20;

    /// <summary>Per organization. Keeps the tag search fast (review finding R12).</summary>
    public const int MaxDistinctTags = 2000;

    // The history is data for an API and never HTML, so names stay readable in the database.
    private static readonly JsonSerializerOptions HistoryJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public Task<Page<AssetInfo>> ListAsync(
        Guid organizationId, Actor actor, AssetFilter filter, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var db = scope.Db;
            IQueryable<Asset> query = db.Set<Asset>();
            if (filter.Type is { } type) query = query.Where(a => a.Type == type);
            if (filter.Criticality is { } criticality) query = query.Where(a => a.Criticality == criticality);
            if (filter.Status is { } status) query = query.Where(a => a.Status == status);
            if (filter.Tag is { } text)
            {
                var tag = AssetIdentifier.NormalizeTag(text);
                query = query.Where(a => db.Set<AssetTagMapping>().Any(m =>
                    m.AssetId == a.Id && db.Set<AssetTag>().Any(t => t.Id == m.TagId && t.Name == tag)));
            }
            if (filter.Search?.Trim() is { Length: > 0 } search)
            {
                var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
                query = query.Where(a => EF.Functions.ILike(a.Name, pattern, "\\") || EF.Functions.ILike(a.CanonicalKey, pattern, "\\"));
            }
            var page = await query.ToPageAsync(after, limit, token);
            var tags = await TagsAsync(db, [.. page.Items.Select(a => a.Id)], token);
            return page.Map(a => new AssetInfo(a, [.. tags[a.Id]]));
        }, ct);

    public Task<AssetInfo> GetAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
            new AssetInfo(await FindAsync(scope.Db, assetId, token), [.. (await TagsAsync(scope.Db, [assetId], token))[assetId]]), ct);

    public Task<AssetInfo> RegisterAsync(Guid organizationId, Actor actor, NewAsset asset, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetWrite, async (scope, token) =>
        {
            var db = scope.Db;
            var key = AssetIdentifier.Canonicalize(asset.Type, asset.Identifier);
            var tags = Normalize(asset.Tags);
            var existing = await db.Set<Asset>().Where(a => a.Type == asset.Type && a.CanonicalKey == key)
                .Select(a => new { a.Name, a.Status }).SingleOrDefaultAsync(token);
            if (existing is not null)
            {
                throw Duplicate(existing.Status == AssetStatus.Archived
                    ? $"Already registered as \"{existing.Name}\", which is archived. Restore it instead."
                    : $"Already registered as \"{existing.Name}\".");
            }

            var created = new Asset
            {
                OrganizationId = organizationId, Type = asset.Type, Name = asset.Name.Trim(), CanonicalKey = key,
                Criticality = asset.Criticality, Classification = asset.Classification,
            };
            db.Add(created);
            try { await db.SaveChangesAsync(token); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                throw Duplicate("Someone else has just registered this asset.");
            }
            await SetTagsAsync(db, created, tags, token);

            var changes = new Changes();
            changes.Add("type", null, EnumText.ToText(created.Type));
            changes.Add("identifier", null, key);
            changes.Add("name", null, created.Name);
            changes.Add("criticality", null, created.Criticality);
            changes.Add("classification", null, Text(created.Classification));
            if (tags.Count > 0) changes.Add("tags", null, tags);
            await RecordAsync(scope, created, AssetAction.Registered, changes, new { type = EnumText.ToText(created.Type) }, token);
            scope.Publish(new AssetRegistered(created.Id, EnumText.ToText(created.Type)));
            return new AssetInfo(created, tags);
        }, ct);

    public Task<AssetInfo> UpdateAsync(
        Guid organizationId, Actor actor, Guid assetId, int? expectedVersion, AssetChange change, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetWrite, async (scope, token) =>
        {
            var db = scope.Db;
            var asset = await LockAsync(db, assetId, token);
            if (expectedVersion is null) throw new PreconditionRequiredException("Send the If-Match header with the ETag of the asset.");
            if (expectedVersion != asset.Version) throw new PreconditionFailedException("The asset was changed in the meantime. Load it again.");
            if (asset.Status == AssetStatus.Archived) throw new ConflictException("The asset is archived. Restore it first.", "asset_archived");

            var changes = new Changes();
            if (change.Name?.Trim() is { } name)
            {
                changes.Add("name", asset.Name, name);
                asset.Name = name;
            }
            if (change.Criticality is { } criticality)
            {
                changes.Add("criticality", asset.Criticality, criticality);
                asset.Criticality = criticality;
            }
            if (change.SetClassification)
            {
                changes.Add("classification", Text(asset.Classification), Text(change.Classification));
                asset.Classification = change.Classification;
            }
            IReadOnlyList<string> tags = [.. (await TagsAsync(db, [assetId], token))[assetId]];
            if (change.Tags is not null && Normalize(change.Tags) is var newTags && !newTags.SequenceEqual(tags))
            {
                changes.Add("tags", tags, newTags);
                await SetTagsAsync(db, asset, newTags, token);
                tags = newTags;
            }
            if (changes.Count > 0)
            {
                asset.Version++;
                await RecordAsync(scope, asset, AssetAction.Updated, changes, new { fields = changes.Keys.Order(StringComparer.Ordinal) }, token);
            }
            return new AssetInfo(asset, tags);
        }, ct);

    public Task ArchiveAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct) =>
        SetStatusAsync(organizationId, actor, assetId, AssetStatus.Archived, AssetAction.Archived, ct);

    public Task RestoreAsync(Guid organizationId, Actor actor, Guid assetId, CancellationToken ct) =>
        SetStatusAsync(organizationId, actor, assetId, AssetStatus.Active, AssetAction.Restored, ct);

    public Task<Page<AssetHistoryInfo>> HistoryAsync(
        Guid organizationId, Actor actor, Guid assetId, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            await FindAsync(scope.Db, assetId, token);
            var page = await scope.Db.Set<AssetHistory>().Where(h => h.AssetId == assetId).ToPageAsync(after, limit, token);
            var profiles = await users.GetAsync([.. page.Items.Select(h => h.ActorId).OfType<Guid>().Distinct()], token);
            return page.Map(h => new AssetHistoryInfo(
                h, h.ActorId is { } id && profiles.TryGetValue(id, out var user) ? user.DisplayName : null));
        }, ct);

    private Task<bool> SetStatusAsync(
        Guid organizationId, Actor actor, Guid assetId, AssetStatus status, AssetAction action, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetWrite, async (scope, token) =>
        {
            var asset = await LockAsync(scope.Db, assetId, token);
            if (asset.Status == status) return false;
            var changes = new Changes();
            changes.Add("status", EnumText.ToText(asset.Status), EnumText.ToText(status));
            asset.Status = status;
            asset.ArchivedAt = status == AssetStatus.Archived ? time.GetUtcNow() : null;
            asset.Version++;
            await RecordAsync(scope, asset, action, changes, new { }, token);
            return true;
        }, ct);

    private static async Task<Asset> FindAsync(ProtectZDbContext db, Guid assetId, CancellationToken ct) =>
        await db.Set<Asset>().SingleOrDefaultAsync(a => a.Id == assetId, ct) ?? throw new NotFoundException("No such asset.");

    /// <summary>Changes to one asset run one after the other, so the version that is compared is the current one.</summary>
    private static async Task<Asset> LockAsync(ProtectZDbContext db, Guid assetId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM public.assets WHERE id = {assetId} FOR NO KEY UPDATE", ct);
        return await FindAsync(db, assetId, ct);
    }

    private static async Task<ILookup<Guid, string>> TagsAsync(ProtectZDbContext db, IReadOnlyCollection<Guid> assetIds, CancellationToken ct) =>
        (await (from m in db.Set<AssetTagMapping>()
                join t in db.Set<AssetTag>() on m.TagId equals t.Id
                where assetIds.Contains(m.AssetId)
                select new { m.AssetId, t.Name }).ToListAsync(ct))
        .OrderBy(t => t.Name, StringComparer.Ordinal).ToLookup(t => t.AssetId, t => t.Name);

    /// <summary>Saves the asset too.</summary>
    private static async Task SetTagsAsync(ProtectZDbContext db, Asset asset, List<string> names, CancellationToken ct)
    {
        // One change of tags at a time in an organization, so that a tag is not deleted while another request starts to use it.
        var key = $"asset_tags:{asset.OrganizationId}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO public.asset_tags (id, organization_id, name)
            SELECT uuidv7(), {asset.OrganizationId}, name FROM unnest({names.ToArray()}) AS name
            ON CONFLICT DO NOTHING
            """, ct);
        var wanted = await db.Set<AssetTag>().Where(t => names.Contains(t.Name)).Select(t => t.Id).ToListAsync(ct);
        var current = await db.Set<AssetTagMapping>().Where(m => m.AssetId == asset.Id).ToListAsync(ct);
        var removed = current.Where(m => !wanted.Contains(m.TagId)).ToList();
        db.RemoveRange(removed);
        db.AddRange(wanted.Except(current.Select(m => m.TagId))
            .Select(id => new AssetTagMapping { OrganizationId = asset.OrganizationId, AssetId = asset.Id, TagId = id }));
        await db.SaveChangesAsync(ct);
        if (removed.Count > 0)
        {
            var ids = removed.Select(m => m.TagId).ToList();
            await db.Set<AssetTag>().Where(t => ids.Contains(t.Id) && !db.Set<AssetTagMapping>().Any(m => m.TagId == t.Id)).ExecuteDeleteAsync(ct);
        }
        if (names.Count > 0 && await db.Set<AssetTag>().CountAsync(ct) > MaxDistinctTags)
            throw new ValidationException("tags", $"An organization can use at most {MaxDistinctTags} different tags. Use existing ones, or remove some from assets.");
    }

    private static List<string> Normalize(IReadOnlyList<string> tags)
    {
        var names = tags.Select(AssetIdentifier.NormalizeTag).Distinct().Order(StringComparer.Ordinal).ToList();
        return names.Count <= MaxTags ? names : throw new ValidationException("tags", $"Use at most {MaxTags} tags.");
    }

    /// <summary>Saves the asset with its history entry. The audit log gets no values, because names can be personal.</summary>
    private static async Task RecordAsync(
        OrganizationScope scope, Asset asset, AssetAction action, Changes changes, object auditData, CancellationToken ct)
    {
        scope.Db.Add(new AssetHistory
        {
            OrganizationId = scope.OrganizationId, AssetId = asset.Id, ActorId = scope.Actor.UserId, Action = action,
            Change = JsonSerializer.Serialize(changes, HistoryJson),
        });
        await scope.Db.SaveChangesAsync(ct);
        scope.Audit($"asset.{EnumText.ToText(action)}", "asset", asset.Id, auditData);
    }

    private static string? Text(AssetClassification? value) => value is { } v ? EnumText.ToText(v) : null;

    private static ConflictException Duplicate(string message) => new(message, "duplicate_asset");

    private sealed class Changes : Dictionary<string, Dictionary<string, object?>>
    {
        /// <summary>Ignores a value that stays the same.</summary>
        public void Add(string field, object? from, object? to)
        {
            if (!Equals(from, to)) Add(field, new() { ["from"] = from, ["to"] = to });
        }
    }
}

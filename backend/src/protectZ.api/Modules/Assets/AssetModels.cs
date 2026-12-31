using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using protectZ.api.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Assets;
using protectZ.domain.Modules.Assets;
using ValidationException = protectZ.domain.Common.Exceptions.ValidationException;

namespace protectZ.api.Modules.Assets;

public sealed record RegisterAssetRequest(
    [Required] string Type,
    [Required, StringLength(200, MinimumLength = 1), NoControlCharacters] string Name,
    [Required, MaxLength(AssetIdentifier.MaxLength)] string Identifier,
    [Range(1, 5)] short? Criticality,
    string? Classification,
    [MaxLength(100)] IReadOnlyList<string>? Tags)
{
    public NewAsset ToNewAsset() => new(
        EnumInput.Parse<AssetType>(Type, "type"), Name, Identifier, Criticality ?? Asset.DefaultCriticality,
        EnumInput.ParseOptional<AssetClassification>(Classification, "classification"), Tags ?? []);
}

/// <summary>
/// Fields that are left out keep their value. Classification can be null to remove it. Type and identifier cannot
/// change: a different identifier is a different asset.
/// </summary>
public sealed record UpdateAssetRequest(
    [StringLength(200, MinimumLength = 1), NoControlCharacters, RegularExpression(@".*\S.*", ErrorMessage = "Enter a name.")] string? Name,
    [Range(1, 5)] short? Criticality,
    [MaxLength(100)] IReadOnlyList<string>? Tags)
{
    /// <summary>Left out: unchanged. Null: removed. A property, not a parameter, so OpenAPI has no default to describe.</summary>
    public JsonElement Classification { get; init; }

    public AssetChange ToChange() => new(
        Name, Criticality, Classification.ValueKind != JsonValueKind.Undefined,
        Classification.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => null,
            JsonValueKind.String => EnumInput.Parse<AssetClassification>(Classification.GetString()!, "classification"),
            _ => throw new ValidationException("classification", "Send text or null."),
        },
        Tags);
}

public sealed record AssetQuery(
    string? Type, [Range(1, 5)] short? Criticality, string? Status, [MaxLength(100)] string? Tag,
    [MaxLength(200), NoControlCharacters] string? Search)
{
    public AssetFilter ToFilter() => new(
        EnumInput.ParseOptional<AssetType>(Type, "type"), Criticality, EnumInput.ParseOptional<AssetStatus>(Status, "status"), Tag, Search);
}

public sealed record AssetResponse(
    Guid Id, string Type, string Name, string Identifier, short Criticality, string? Classification, string Status,
    IReadOnlyList<string> Tags, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ArchivedAt)
{
    public static AssetResponse From(AssetInfo info)
    {
        var a = info.Asset;
        return new(a.Id, EnumText.ToText(a.Type), a.Name, a.CanonicalKey, a.Criticality,
            a.Classification is { } c ? EnumText.ToText(c) : null, EnumText.ToText(a.Status), info.Tags, a.Version, a.CreatedAt, a.UpdatedAt, a.ArchivedAt);
    }
}

public sealed record AssetHistoryResponse(
    Guid Id, DateTimeOffset CreatedAt, string Action, Guid? ActorId, string? ActorName, JsonElement Changes)
{
    public static AssetHistoryResponse From(AssetHistoryInfo info)
    {
        using var changes = JsonDocument.Parse(info.Entry.Change);
        return new(info.Entry.Id, info.Entry.CreatedAt, EnumText.ToText(info.Entry.Action), info.Entry.ActorId, info.ActorName, changes.RootElement.Clone());
    }
}

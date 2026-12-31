using System.Text.Json.Serialization;
using protectZ.application.Common.Messaging;

namespace protectZ.application.Modules.Assets.Contracts;

/// <param name="AssetId">New asset.</param>
/// <param name="AssetType">Such as domain, as in the API.</param>
public sealed record AssetRegistered(Guid AssetId, [property: JsonPropertyName("type")] string AssetType) : MessageData
{
    public const string Type = "asset.registered.v1";
    public override string MessageType => Type;
}

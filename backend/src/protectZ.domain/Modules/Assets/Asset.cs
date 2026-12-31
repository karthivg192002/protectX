using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Assets;

public enum AssetType
{
    Domain, Subdomain, IpAddress, Website, WebApplication, Api, Repository, Server, CloudResource, Container, Database,
    DeploymentEnvironment, MonitoredDirectory,
}

public enum AssetStatus { Active, Archived }

/// <summary>How sensitive the data in the asset is.</summary>
public enum AssetClassification { Public, Internal, Confidential, Restricted }

/// <summary>Something the organization owns. Registering it does not permit scanning it.</summary>
[Table("assets")]
public sealed class Asset : TenantEntity
{
    public const short DefaultCriticality = 3;

    public required AssetType Type { get; init; }
    public required string Name { get; set; }

    /// <summary>Result of <see cref="AssetIdentifier.Canonicalize"/>. Unique per organization and type. Never changes.</summary>
    public required string CanonicalKey { get; init; }

    /// <summary>1 (low) to 5 (high).</summary>
    public short Criticality { get; set; } = DefaultCriticality;
    public AssetClassification? Classification { get; set; }
    public AssetStatus Status { get; set; } = AssetStatus.Active;
    public DateTimeOffset? ArchivedAt { get; set; }

    /// <summary>Goes up with every change, also of tags. Clients send it back in If-Match.</summary>
    public int Version { get; set; } = 1;
}

/// <summary>A tag of the organization. The name is the result of <see cref="AssetIdentifier.NormalizeTag"/>.</summary>
[Table("asset_tags")]
public sealed class AssetTag : TenantEntity
{
    public required string Name { get; init; }
}

[Table("asset_tag_mappings")]
public sealed class AssetTagMapping : TenantEntity
{
    public required Guid AssetId { get; init; }
    public required Guid TagId { get; init; }
}

public enum AssetAction { Registered, Updated, Archived, Restored }

/// <summary>What changed in an asset, for its users. The audit log proves that it happened and holds no values.</summary>
[Table("asset_history")]
public sealed class AssetHistory : AppendOnlyEntity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required Guid AssetId { get; init; }
    public Guid? ActorId { get; init; }
    public required AssetAction Action { get; init; }

    /// <summary>JSON object: for each changed field the old and new value, as { "from": …, "to": … }.</summary>
    public required string Change { get; init; }
}

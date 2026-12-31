using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Organizations;

public enum OrganizationKind { Personal, Organization }

public enum OrganizationStatus { Active, PendingDeletion }

/// <summary>A tenant. A personal workspace is an organization of kind Personal.</summary>
[Table("organizations")]
public sealed class Organization : Entity
{
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required OrganizationKind Kind { get; init; }
    public OrganizationStatus Status { get; set; } = OrganizationStatus.Active;

    /// <summary>JSON object.</summary>
    public string Settings { get; set; } = "{}";
}

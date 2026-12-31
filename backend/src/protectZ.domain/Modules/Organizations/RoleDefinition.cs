using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Organizations;

/// <summary>Row in roles. Without an organization it is a system role that matches a <see cref="Role"/>.</summary>
[Table("roles")]
public sealed class RoleDefinition : Entity
{
    public required string Key { get; init; }
    public required string Name { get; set; }
    public Guid? OrganizationId { get; init; }
}

[Table("permissions")]
public sealed class PermissionDefinition : Entity
{
    public required string Key { get; init; }
    public required string Description { get; set; }
}

[Table("role_permissions")]
public sealed class RolePermissionGrant : Entity
{
    public required Guid RoleId { get; init; }
    public required Guid PermissionId { get; init; }
}

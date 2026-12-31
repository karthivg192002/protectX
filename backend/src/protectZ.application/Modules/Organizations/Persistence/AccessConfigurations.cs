using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Organizations;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Organizations.Persistence;

internal sealed class RoleDefinitionConfiguration : IEntityTypeConfiguration<RoleDefinition>
{
    public void Configure(EntityTypeBuilder<RoleDefinition> builder)
    {
        builder.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        // Without this, PostgreSQL would accept two system roles with the same key.
        builder.HasIndex(r => new { r.OrganizationId, r.Key }).IsUnique().AreNullsDistinct(false);
        builder.HasData(SystemAccess.Roles);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<PermissionDefinition>
{
    public void Configure(EntityTypeBuilder<PermissionDefinition> builder)
    {
        builder.HasIndex(p => p.Key).IsUnique();
        builder.HasData(SystemAccess.Permissions);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermissionGrant>
{
    public void Configure(EntityTypeBuilder<RolePermissionGrant> builder)
    {
        builder.HasOne<RoleDefinition>().WithMany().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PermissionDefinition>().WithMany().HasForeignKey(p => p.PermissionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.RoleId, p.PermissionId }).IsUnique();
        builder.HasData(SystemAccess.RolePermissions);
    }
}

/// <summary>
/// Seed rows built from <see cref="AccessPolicy"/>, so a change to the policy requires a new migration and the
/// database cannot silently differ from the code.
/// </summary>
internal static class SystemAccess
{
    private static readonly Dictionary<string, string> Descriptions = new()
    {
        [P.OrgRead] = "View the organization",
        [P.OrgManage] = "Change the organization profile and settings",
        [P.OrgDelete] = "Delete the organization or transfer ownership",
        [P.MemberRead] = "View members and roles",
        [P.MemberManage] = "Invite, change and remove members",
        [P.AssetRead] = "View assets",
        [P.AssetWrite] = "Create, change and archive assets",
        [P.ScanRun] = "Run passive scans",
        [P.ScanAuthorizeActive] = "Authorize active scans",
        [P.BaselineApprove] = "Approve integrity baselines",
        [P.ActionApprove] = "Approve remediation actions",
        [P.AuditRead] = "View the audit log",
    };

    public static object[] Roles => [.. Enum.GetValues<Role>()
        .Select(r => new { Id = RoleId(r), Key = EnumText.ToText(r), Name = r.ToString() })];

    public static object[] Permissions => [.. Descriptions
        .Select(d => new { Id = StableId($"permission:{d.Key}"), d.Key, Description = d.Value })];

    public static object[] RolePermissions => [.. Enum.GetValues<Role>().SelectMany(role =>
        AccessPolicy.PermissionsOf(role).Order(StringComparer.Ordinal).Select(key => new
        {
            Id = StableId($"role_permission:{EnumText.ToText(role)}:{key}"),
            RoleId = RoleId(role),
            PermissionId = StableId($"permission:{key}"),
        }))];

    private static Guid RoleId(Role role) => StableId($"role:{EnumText.ToText(role)}");

    /// <summary>The same name always gives the same ID (UUIDv8). Changing this would replace every seed row.</summary>
    private static Guid StableId(string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}

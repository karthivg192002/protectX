using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Organizations;

public enum MemberStatus { Active, Suspended }

[Table("organization_members")]
public sealed class OrganizationMember : TenantEntity
{
    public required Guid UserId { get; init; }
    public MemberStatus Status { get; set; } = MemberStatus.Active;
}

[Table("member_roles")]
public sealed class MemberRole : TenantEntity
{
    public required Guid MemberId { get; init; }
    public required Guid RoleId { get; init; }
}

[Table("invitations")]
public sealed class Invitation : TenantEntity
{
    public required string Email { get; init; }
    public required Guid RoleId { get; init; }

    /// <summary>User who sent it. Their rights are checked again on acceptance. Null in rows from before this was recorded.</summary>
    public Guid? InvitedBy { get; init; }

    /// <summary>Hash only. The token itself is never stored.</summary>
    public required byte[] TokenHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? AcceptedAt { get; set; }
}

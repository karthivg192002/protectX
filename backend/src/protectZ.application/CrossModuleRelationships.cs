using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.domain.Common.Audit;
using protectZ.domain.Common.Idempotency;
using protectZ.domain.Common.Messaging;
using protectZ.domain.Modules.Assets;
using protectZ.domain.Modules.FileIntegrity;
using protectZ.domain.Modules.Identity;
using protectZ.domain.Modules.Notifications;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application;

/// <summary>Foreign keys between modules. They are kept here so that no module depends on another module's entities.</summary>
internal sealed class OrganizationMemberUserKey : IEntityTypeConfiguration<OrganizationMember>
{
    public void Configure(EntityTypeBuilder<OrganizationMember> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
}

/// <summary>The actor and target have no foreign key, because entries outlive them.</summary>
internal sealed class AuditLogOrganizationKey : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class OutboxOrganizationKey : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(m => m.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class InboxOrganizationKey : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(m => m.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class IdempotencyKeyOrganizationKey : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(k => k.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AssetOrganizationKey : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AssetTagOrganizationKey : IEntityTypeConfiguration<AssetTag>
{
    public void Configure(EntityTypeBuilder<AssetTag> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AssetHistoryActorKey : IEntityTypeConfiguration<AssetHistory>
{
    public void Configure(EntityTypeBuilder<AssetHistory> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(h => h.ActorId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AgentAssetKey : IEntityTypeConfiguration<Agent>
{
    public void Configure(EntityTypeBuilder<Agent> builder) =>
        builder.HasOne<Asset>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.AssetId }).HasPrincipalKey(a => new { a.OrganizationId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AgentEnrollmentTokenAssetKey : IEntityTypeConfiguration<AgentEnrollmentToken>
{
    public void Configure(EntityTypeBuilder<AgentEnrollmentToken> builder) =>
        builder.HasOne<Asset>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.AssetId }).HasPrincipalKey(a => new { a.OrganizationId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AgentEnrollmentTokenUserKey : IEntityTypeConfiguration<AgentEnrollmentToken>
{
    public void Configure(EntityTypeBuilder<AgentEnrollmentToken> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class IntegrityBaselineUserKey : IEntityTypeConfiguration<IntegrityBaseline>
{
    public void Configure(EntityTypeBuilder<IntegrityBaseline> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class FileApprovalUserKey : IEntityTypeConfiguration<FileApproval>
{
    public void Configure(EntityTypeBuilder<FileApproval> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class FileChangeEventUserKey : IEntityTypeConfiguration<FileChangeEvent>
{
    public void Configure(EntityTypeBuilder<FileChangeEvent> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class NotificationUserKey : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class NotificationOrganizationKey : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class NotificationPreferenceUserKey : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder) =>
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class NotificationPreferenceOrganizationKey : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder) =>
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
}

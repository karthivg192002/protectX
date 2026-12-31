using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Entities;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.application.Modules.FileIntegrity.Persistence;

internal static class Keys
{
    /// <summary>A foreign key that includes the organization, so that a row cannot point to another tenant.</summary>
    public static void BelongsTo<T, TParent>(this EntityTypeBuilder<T> builder, Expression<Func<T, object?>> key)
        where T : class, ITenantOwned where TParent : TenantEntity =>
        builder.HasOne<TParent>().WithMany().HasForeignKey(key).HasPrincipalKey(p => new { p.OrganizationId, p.Id }).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class AgentConfiguration : IEntityTypeConfiguration<Agent>
{
    public void Configure(EntityTypeBuilder<Agent> builder)
    {
        builder.HasEnumText(a => a.Platform);
        builder.HasEnumText(a => a.Status);
        builder.HasIndex(a => new { a.OrganizationId, a.AssetId }).IsUnique();
        builder.HasIndex(a => new { a.OrganizationId, a.Status, a.LastHeartbeatAt });
    }
}

internal sealed class AgentEnrollmentTokenConfiguration : IEntityTypeConfiguration<AgentEnrollmentToken>
{
    public void Configure(EntityTypeBuilder<AgentEnrollmentToken> builder) => builder.HasIndex(t => t.TokenHash).IsUnique();
}

internal sealed class AgentCertificateConfiguration : IEntityTypeConfiguration<AgentCertificate>
{
    public void Configure(EntityTypeBuilder<AgentCertificate> builder)
    {
        builder.BelongsTo<AgentCertificate, Agent>(c => new { c.OrganizationId, c.AgentId });
        builder.HasIndex(c => c.Thumbprint).IsUnique();
    }
}

internal sealed class AgentEventBatchConfiguration : IEntityTypeConfiguration<AgentEventBatch>
{
    public void Configure(EntityTypeBuilder<AgentEventBatch> builder)
    {
        builder.Property(b => b.Events).HasColumnType("jsonb");
        builder.BelongsTo<AgentEventBatch, Agent>(b => new { b.OrganizationId, b.AgentId });
        builder.HasIndex(b => new { b.OrganizationId, b.AgentId, b.CreatedAt }).HasFilter("processed_at IS NULL").HasDatabaseName("ix_agent_event_batches_waiting");
        builder.HasIndex(b => new { b.OrganizationId, b.ProcessedAt });
    }
}

internal sealed class MonitoredDirectoryConfiguration : IEntityTypeConfiguration<MonitoredDirectory>
{
    public void Configure(EntityTypeBuilder<MonitoredDirectory> builder)
    {
        builder.HasEnumText(d => d.Status);
        builder.BelongsTo<MonitoredDirectory, Agent>(d => new { d.OrganizationId, d.AgentId });
        builder.HasIndex(d => new { d.OrganizationId, d.AgentId, d.Path }).IsUnique();
    }
}

internal sealed class MonitoredFileConfiguration : IEntityTypeConfiguration<MonitoredFile>
{
    public void Configure(EntityTypeBuilder<MonitoredFile> builder)
    {
        builder.BelongsTo<MonitoredFile, MonitoredDirectory>(f => new { f.OrganizationId, f.DirectoryId });
        builder.HasIndex(f => new { f.OrganizationId, f.DirectoryId, f.Path }).IsUnique();
    }
}

internal sealed class IntegrityBaselineConfiguration : IEntityTypeConfiguration<IntegrityBaseline>
{
    public void Configure(EntityTypeBuilder<IntegrityBaseline> builder)
    {
        builder.HasEnumText(b => b.Status);
        builder.BelongsTo<IntegrityBaseline, MonitoredDirectory>(b => new { b.OrganizationId, b.DirectoryId });
        builder.HasIndex(b => new { b.OrganizationId, b.DirectoryId, b.Version }).IsUnique();
        builder.HasIndex(b => new { b.OrganizationId, b.DirectoryId }).IsUnique().HasFilter("status = 'trusted'").HasDatabaseName("ix_integrity_baselines_trusted");
    }
}

internal sealed class IntegrityBaselineFileConfiguration : IEntityTypeConfiguration<IntegrityBaselineFile>
{
    public void Configure(EntityTypeBuilder<IntegrityBaselineFile> builder)
    {
        builder.BelongsTo<IntegrityBaselineFile, IntegrityBaseline>(f => new { f.OrganizationId, f.BaselineId });
        builder.HasIndex(f => new { f.OrganizationId, f.BaselineId, f.Path }).IsUnique();
    }
}

internal sealed class FileChangeEventConfiguration : IEntityTypeConfiguration<FileChangeEvent>
{
    public void Configure(EntityTypeBuilder<FileChangeEvent> builder)
    {
        builder.HasEnumText(c => c.ChangeType);
        builder.HasEnumText(c => c.Classification);
        builder.BelongsTo<FileChangeEvent, MonitoredDirectory>(c => new { c.OrganizationId, c.DirectoryId });
        builder.BelongsTo<FileChangeEvent, Agent>(c => new { c.OrganizationId, c.AgentId });
        builder.HasIndex(c => new { c.OrganizationId, c.CreatedAt, c.Id });
        builder.HasIndex(c => new { c.OrganizationId, c.DirectoryId, c.Path, c.CreatedAt });
        builder.HasIndex(c => new { c.OrganizationId, c.DirectoryId, c.CreatedAt, c.Id }).HasFilter("classification <> 'approved'").HasDatabaseName("ix_file_change_events_open");
    }
}

internal sealed class FileApprovalConfiguration : IEntityTypeConfiguration<FileApproval>
{
    public void Configure(EntityTypeBuilder<FileApproval> builder)
    {
        builder.BelongsTo<FileApproval, FileChangeEvent>(a => new { a.OrganizationId, a.ChangeId });
        builder.BelongsTo<FileApproval, MonitoredDirectory>(a => new { a.OrganizationId, a.DirectoryId });
        builder.HasIndex(a => new { a.OrganizationId, a.DirectoryId, a.Path, a.CreatedAt });
    }
}

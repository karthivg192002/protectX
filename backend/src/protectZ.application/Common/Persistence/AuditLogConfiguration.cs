using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.domain.Common.Audit;

namespace protectZ.application.Common.Persistence;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.HasEnumText(a => a.ActorType);
        builder.Property(a => a.Data).HasColumnType("jsonb");
        // The trigger in the AuditLog migration sets these, and sm_app has no right to insert them.
        builder.Property(a => a.ChainSeq).ValueGeneratedNever().Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(a => a.PrevHash).Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(a => a.Hash).Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.HasIndex(a => new { a.OrganizationId, a.ChainSeq }).IsUnique();
        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt, a.Id });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Assets;

namespace protectZ.application.Modules.Assets.Persistence;

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.HasEnumText(a => a.Type);
        builder.HasEnumText(a => a.Status);
        builder.HasEnumText(a => a.Classification);
        builder.ToTable(t => t.HasCheckConstraint("ck_assets_criticality", "criticality BETWEEN 1 AND 5"));
        builder.HasIndex(a => new { a.OrganizationId, a.Type, a.CanonicalKey }).IsUnique();
        builder.HasIndex(a => new { a.OrganizationId, a.Type, a.Status });
        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt, a.Id });
    }
}

internal sealed class AssetTagConfiguration : IEntityTypeConfiguration<AssetTag>
{
    public void Configure(EntityTypeBuilder<AssetTag> builder) =>
        builder.HasIndex(t => new { t.OrganizationId, t.Name }).IsUnique();
}

internal sealed class AssetTagMappingConfiguration : IEntityTypeConfiguration<AssetTagMapping>
{
    public void Configure(EntityTypeBuilder<AssetTagMapping> builder)
    {
        builder.HasOne<Asset>().WithMany().HasForeignKey(m => new { m.OrganizationId, m.AssetId })
            .HasPrincipalKey(a => new { a.OrganizationId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssetTag>().WithMany().HasForeignKey(m => new { m.OrganizationId, m.TagId })
            .HasPrincipalKey(t => new { t.OrganizationId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.OrganizationId, m.AssetId, m.TagId }).IsUnique();
    }
}

internal sealed class AssetHistoryConfiguration : IEntityTypeConfiguration<AssetHistory>
{
    public void Configure(EntityTypeBuilder<AssetHistory> builder)
    {
        builder.HasEnumText(h => h.Action);
        builder.Property(h => h.Change).HasColumnType("jsonb");
        builder.HasOne<Asset>().WithMany().HasForeignKey(h => new { h.OrganizationId, h.AssetId })
            .HasPrincipalKey(a => new { a.OrganizationId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.OrganizationId, h.AssetId, h.CreatedAt, h.Id });
    }
}

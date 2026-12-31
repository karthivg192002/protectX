using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.Email).HasColumnType("citext");
        builder.HasEnumText(u => u.Status);
        builder.HasIndex(u => u.Email).IsUnique();
    }
}

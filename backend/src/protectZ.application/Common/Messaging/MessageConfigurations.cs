using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.domain.Common.Messaging;

namespace protectZ.application.Common.Messaging;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Payload).HasColumnType("jsonb");
        builder.HasIndex(m => m.Id).HasFilter("published_at IS NULL").HasDatabaseName("ix_outbox_messages_unpublished");
        builder.HasIndex(m => m.PublishedAt);
        builder.HasIndex(m => m.OrganizationId);
    }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.HasKey(m => new { m.Consumer, m.MessageId });
        builder.Property(m => m.ProcessedAt).HasDefaultValueSql("now()");
        builder.HasIndex(m => m.ProcessedAt);
        builder.HasIndex(m => m.OrganizationId);
    }
}

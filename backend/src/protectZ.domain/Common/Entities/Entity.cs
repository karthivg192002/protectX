namespace protectZ.domain.Common.Entities;

/// <summary>Base of append-only rows. Everything that can change derives from <see cref="Entity"/>.</summary>
public abstract class AppendOnlyEntity
{
    /// <summary>UUIDv7, so keys are ordered by time (ADR-015).</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Set by the database.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
}

public abstract class Entity : AppendOnlyEntity
{
    /// <summary>Set by the database on insert and by the database context on update.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
}

/// <summary>A row that belongs to one organization. The context adds the tenant filter to every such entity.</summary>
public interface ITenantOwned
{
    Guid OrganizationId { get; }
}

/// <summary>Usual base of tenant-owned rows. The context also adds the key that tenant-safe foreign keys point to.</summary>
public abstract class TenantEntity : Entity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
}

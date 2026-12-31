using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using protectZ.domain.Common.Entities;

namespace protectZ.application.Common.Persistence;

/// <summary>
/// The single database context. Modules add tables by placing an IEntityTypeConfiguration in
/// Modules/&lt;Name&gt;/Persistence. Give each entity a [Table] name: a name set later, in the configuration, would make
/// constraint names depend on the order in which entities are configured. Names become snake_case and every table is created in the public schema.
/// Tenant data is reachable only inside <see cref="ITenantSession"/>.
/// </summary>
public class ProtectZDbContext : DbContext
{
    public ProtectZDbContext(DbContextOptions<ProtectZDbContext> options) : base(options) { }

    // For derived contexts only. Dependency injection must not pick it: the untyped options are those of whichever
    // context was registered last, which may connect as another database role.
    protected ProtectZDbContext(DbContextOptions options) : base(options) { }

    private static readonly MethodInfo ConfigureTenantMethod =
        typeof(ProtectZDbContext).GetMethod(nameof(ConfigureTenant), BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Null outside a tenant session, so the filter then matches no rows.</summary>
    public Guid? CurrentOrganizationId { get; internal set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(DatabaseNaming.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProtectZDbContext).Assembly);

        foreach (var type in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).ToList())
        {
            if (type.IsSubclassOf(typeof(AppendOnlyEntity)))
            {
                modelBuilder.Entity(type, entity =>
                {
                    entity.Property(nameof(Entity.Id)).ValueGeneratedNever();
                    entity.Property(nameof(Entity.CreatedAt)).HasDefaultValueSql("now()");
                    if (type.IsSubclassOf(typeof(Entity)))
                        entity.Property(nameof(Entity.UpdatedAt)).HasDefaultValueSql("now()");
                });
            }
            if (type.IsAssignableTo(typeof(ITenantOwned)))
                ConfigureTenantMethod.MakeGenericMethod(type).Invoke(this, [modelBuilder]);
        }
    }

    // First isolation layer. The second is row-level security, which also covers raw SQL.
    private void ConfigureTenant<T>(ModelBuilder modelBuilder) where T : class, ITenantOwned
    {
        modelBuilder.Entity<T>().HasQueryFilter(e => e.OrganizationId == CurrentOrganizationId);
        // Target of composite foreign keys, so that a row cannot point to another tenant.
        if (typeof(T).IsSubclassOf(typeof(TenantEntity)))
            modelBuilder.Entity<T>().HasAlternateKey(nameof(TenantEntity.OrganizationId), nameof(TenantEntity.Id));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Conventions.Add(_ => new DatabaseNamingConvention());

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampUpdates();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampUpdates();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampUpdates()
    {
        foreach (var entry in ChangeTracker.Entries<Entity>().Where(e => e.State == EntityState.Modified))
            entry.Property(e => e.UpdatedAt).CurrentValue = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// The same tables through the sm_auth role: identity tables, plus the one user's memberships named in app.user_id.
/// Only the Identity module and <see cref="IAuthLookup"/> use it. sm_app cannot read password hashes, sessions or tokens.
/// </summary>
public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : ProtectZDbContext(options);

/// <summary>
/// The same tables through the sm_ops role, for platform jobs: it reads and marks the outbox of all tenants. Used by
/// Common/Messaging and by the organization list of platform operators. sm_ops can list organizations but not read
/// their data; it gets counts only, from the function platform_organization_usage.
/// </summary>
public sealed class OpsDbContext(DbContextOptions<OpsDbContext> options) : ProtectZDbContext(options);

/// <summary>Used by dotnet ef. Generating a migration needs no server; applying one reads the same setting as the API.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ProtectZDbContext>
{
    public ProtectZDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Database") ?? "Host=not-configured";
        return new(DatabaseNaming.Options<ProtectZDbContext>(connection));
    }
}

public static partial class DatabaseNaming
{
    public const string Schema = "public";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public static DbContextOptionsBuilder UseProtectZDatabase(this DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();

    public static DbContextOptions<T> Options<T>(string connectionString) where T : DbContext =>
        (DbContextOptions<T>)new DbContextOptionsBuilder<T>().UseProtectZDatabase(connectionString).Options;

    [GeneratedRegex("^[a-z][a-z0-9]*(_[a-z0-9]+)*$")]
    internal static partial Regex SnakeCase();
}

/// <summary>Rejects the model when an explicit ToTable or HasColumnName breaks the naming or schema rule.</summary>
internal sealed class DatabaseNamingConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entity in modelBuilder.Metadata.GetEntityTypes())
        {
            if (entity.GetTableName() is not { } table) continue;

            if (entity.GetSchema() is { } schema && schema != DatabaseNaming.Schema)
                throw new InvalidOperationException($"Table '{schema}.{table}' must be in the '{DatabaseNaming.Schema}' schema.");

            foreach (var name in entity.GetProperties().Select(p => p.GetColumnName()).Prepend(table))
            {
                if (!DatabaseNaming.SnakeCase().IsMatch(name))
                    throw new InvalidOperationException($"Database name '{name}' (table '{table}') must be snake_case.");
            }
        }
    }
}

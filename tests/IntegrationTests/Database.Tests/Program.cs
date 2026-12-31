using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using protectZ.application.Common.Audit;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Assets.Contracts;
using protectZ.domain.Common.Idempotency;
using protectZ.domain.Modules.Assets;
using protectZ.domain.Modules.Identity;
using protectZ.domain.Modules.Organizations;

// Run through scripts/test-database.sh, which provides an empty database prepared by bootstrap.sql. TC-ORG-004
string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is not set.");
// One pooled connection per role, so that consecutive calls really reuse the same connection. Npgsql's own reset is off,
// because it would hide a tenant setting that outlives its transaction.
string Connection(string role) => new NpgsqlConnectionStringBuilder
{
    Host = Env("PROTECTZ_TEST_PGHOST"), Port = int.Parse(Env("PROTECTZ_TEST_PGPORT")), Database = Env("PROTECTZ_TEST_PGDATABASE"),
    Username = $"sm_{role}", Password = Env($"SM_{role.ToUpperInvariant()}_PASSWORD"), MaxPoolSize = 1, NoResetOnClose = true, Timeout = 5,
}.ConnectionString;
ProtectZDbContext Context(string role) => new(DatabaseNaming.Options<ProtectZDbContext>(Connection(role)));

async Task<T> Raw<T>(string role, string sql, string? setting = null, string value = "")
{
    await using var connection = new NpgsqlConnection(Connection(role));
    await connection.OpenAsync();
    await using var tx = await connection.BeginTransactionAsync();
    if (setting is not null)
    {
        await using var set = new NpgsqlCommand("select set_config(@s, @v, true)", connection) { Parameters = { new("s", setting), new("v", value) } };
        await set.ExecuteNonQueryAsync();
    }
    await using var command = new NpgsqlCommand(sql, connection);
    var result = (T)(await command.ExecuteScalarAsync())!;
    await tx.CommitAsync();
    return result;
}
Task<long> Count(string role, string from, string? setting = null, string value = "") => Raw<long>(role, $"select count(*) from {from}", setting, value);

async Task Fails(string state, string name, Func<Task> action)
{
    string actual = "no error";
    try { await action(); }
    catch (Exception e) { actual = (e as PostgresException ?? e.InnerException as PostgresException)?.SqlState ?? e.GetType().Name; }
    Check.That(actual == state, $"{name} (expected {state}, got {actual})");
}
const string Denied = "42501", ForeignKey = "23503", Unique = "23505", CheckFailed = "23514";

// --- Migrations: up, completely down, and up again, as the restricted migrator role.
await using (var db = Context("migrator"))
{
    await db.Database.MigrateAsync();
    await db.GetService<IMigrator>().MigrateAsync("0");
    Check.That(await Count("migrator", "pg_tables where schemaname = 'public' and tablename <> '__ef_migrations_history'") == 0, "down removes every table");
    Check.That(await Count("migrator", "pg_proc p join pg_roles r on r.oid = p.proowner where r.rolname = 'sm_migrator'") == 0, "down removes every function");
    await db.Database.MigrateAsync();
    Check.That(!(await db.Database.GetPendingMigrationsAsync()).Any(), "no pending migrations");
}

// --- Catalogue rules. New tables are covered automatically.
Check.That(await Count("migrator", "pg_tables where schemaname not in ('public', 'pg_catalog', 'information_schema')") == 0, "tables only in public");
const string Unprotected = """
    pg_class c join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'public' and c.relkind in ('r', 'p')
      and (c.relname in ('organizations', 'role_permissions')
           or exists (select 1 from pg_attribute a where a.attrelid = c.oid and a.attname = 'organization_id' and not a.attisdropped))
      and not (c.relrowsecurity and c.relforcerowsecurity
               and exists (select 1 from pg_policy p where p.polrelid = c.oid and p.polname = 'tenant_isolation'))
    """;
Check.That(await Count("migrator", Unprotected) == 0, "every tenant table has forced row-level security");
await using (var connection = new NpgsqlConnection(Connection("migrator")))
{
    await connection.OpenAsync();
    await using var tx = await connection.BeginTransactionAsync();
    await new NpgsqlCommand("create table public.forgotten (organization_id uuid not null)", connection).ExecuteNonQueryAsync();
    Check.That((long)(await new NpgsqlCommand($"select count(*) from {Unprotected}", connection).ExecuteScalarAsync())! == 1, "the check above detects an unprotected table");
    await tx.RollbackAsync();
}
Check.That(await Count("migrator", "pg_roles where rolname like 'sm\\_%' and (rolsuper or rolbypassrls or rolcreaterole or rolcreatedb)") == 0, "no role can bypass row-level security");
Check.That(await Count("migrator", "pg_class c join pg_roles r on r.oid = c.relowner join pg_namespace n on n.oid = c.relnamespace where n.nspname = 'public' and c.relkind = 'r' and r.rolname <> 'sm_migrator'") == 0, "the migrator owns every table");

// --- Seed equals the access policy.
await using (var db = Context("app"))
{
    var rows = await (from rp in db.Set<RolePermissionGrant>()
                      join r in db.Set<RoleDefinition>() on rp.RoleId equals r.Id
                      join p in db.Set<PermissionDefinition>() on rp.PermissionId equals p.Id
                      select new { Role = r.Key, Permission = p.Key }).ToListAsync();
    var seeded = rows.Select(r => $"{r.Role}:{r.Permission}").ToHashSet();
    var expected = Enum.GetValues<Role>().SelectMany(r => AccessPolicy.PermissionsOf(r).Select(p => $"{EnumText.ToText(r)}:{p}")).ToHashSet();
    Check.That(seeded.SetEquals(expected), "seeded role permissions match AccessPolicy");
}

// --- Two tenants, created through the application role.
var ann = new User { Email = "ann@example.test", DisplayName = "x", SecurityStamp = "s" };
var bob = new User { Email = "bob@example.test", DisplayName = "x", SecurityStamp = "s" };
await using (var db = Context("auth")) { db.AddRange(ann, bob); await db.SaveChangesAsync(); }
Guid viewer;
await using (var db = Context("app")) viewer = await db.Set<RoleDefinition>().Where(r => r.Key == "viewer").Select(r => r.Id).SingleAsync();

async Task<(Guid Org, Guid Member)> CreateTenant(string slug, User user, byte token)
{
    await using var db = Context("app");
    var org = new Organization { Name = slug, Slug = slug, Kind = OrganizationKind.Organization };
    var member = new OrganizationMember { OrganizationId = org.Id, UserId = user.Id };
    return await new TenantSession(db).RunAsync(org.Id, async (d, ct) =>
    {
        d.AddRange(org, member,
            new MemberRole { OrganizationId = org.Id, MemberId = member.Id, RoleId = viewer },
            new Invitation { OrganizationId = org.Id, Email = "new@example.test", RoleId = viewer, TokenHash = [token, 0xFF], ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) },
            new Actor(user.Id, true, "test").Entry(org.Id, "organization.created", "organization", org.Id, new { }));
        await d.SaveChangesAsync(ct);
        var asset = new Asset { OrganizationId = org.Id, Type = AssetType.Domain, Name = "x", CanonicalKey = "same.example" };
        var tag = new AssetTag { OrganizationId = org.Id, Name = "same" };
        d.AddRange(asset, tag, new AssetTagMapping { OrganizationId = org.Id, AssetId = asset.Id, TagId = tag.Id },
            new AssetHistory { OrganizationId = org.Id, AssetId = asset.Id, ActorId = user.Id, Action = AssetAction.Registered, Change = "{}" },
            new IdempotencyKey
            {
                OrganizationId = org.Id, UserId = user.Id, Route = "POST /x", Key = "same", RequestSha256 = [token], Response = "{}",
                CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
            });
        await d.SaveChangesAsync(ct);
        return (org.Id, member.Id);
    });
}
var a = await CreateTenant("tenant-a", ann, 1);
var b = await CreateTenant("tenant-b", bob, 2);
string A = a.Org.ToString(), B = b.Org.ToString();
Task InTenant(Guid org, Func<ProtectZDbContext, CancellationToken, Task> work) => Task.Run(async () =>
{
    await using var db = Context("app");
    await new TenantSession(db).RunAsync(org, async (d, ct) => { await work(d, ct); return 0; });
});

// --- Reads
string[] tenantTables = ["organizations", "organization_members", "member_roles", "invitations", "audit_logs", "assets", "asset_tags", "asset_tag_mappings", "asset_history", "idempotency_keys"];
foreach (var table in tenantTables)
{
    Check.That(await Count("app", table) == 0, $"{table}: no context returns zero rows");
    Check.That(await Count("app", table, "app.tenant_id", B) == 1, $"{table}: tenant B sees only its row");
    var key = table == "organizations" ? "id" : "organization_id";
    Check.That(await Count("app", $"{table} where {key} = '{A}'", "app.tenant_id", B) == 0, $"{table}: raw SQL for tenant A returns nothing");
    Check.That(await Count("migrator", table) == 0, $"{table}: forced for the owner too");
}
await InTenant(b.Org, async (d, ct) =>
{
    Check.That((await d.Set<OrganizationMember>().SingleAsync(ct)).Id == b.Member, "EF query sees own member only");
    Check.That((await d.Set<OrganizationMember>().IgnoreQueryFilters().ToListAsync(ct)).Count == 1, "database still isolates when the EF filter is off");
});
await using (var db = Context("app"))
{
    Check.That(!await db.Set<OrganizationMember>().AnyAsync(), "EF without a session returns nothing");
    // The owner filter alone, checked where the database would allow the row.
    await using var tx = await db.Database.BeginTransactionAsync();
    await db.Database.ExecuteSqlAsync($"select set_config('app.tenant_id', {A}, true)");
    Check.That(!await db.Set<OrganizationMember>().AnyAsync() && await db.Set<OrganizationMember>().IgnoreQueryFilters().AnyAsync(), "EF filter works on its own");
}

// --- Writes
await InTenant(b.Org, async (d, ct) =>
{
    Check.That(await d.Database.ExecuteSqlAsync($"update organization_members set status = 'suspended' where id = {a.Member}", ct) == 0, "update of tenant A changes nothing");
    Check.That(await d.Database.ExecuteSqlAsync($"delete from organization_members where id = {a.Member}", ct) == 0, "delete of tenant A changes nothing");
});
await Fails(Denied, "insert into tenant A", () => InTenant(b.Org, async (d, ct) =>
{
    d.Add(new OrganizationMember { OrganizationId = a.Org, UserId = bob.Id });
    await d.SaveChangesAsync(ct);
}));
await Fails(Denied, "moving a row to tenant A", () => InTenant(b.Org, (d, ct) =>
    d.Database.ExecuteSqlAsync($"update invitations set organization_id = {a.Org}", ct)));
await Fails(ForeignKey, "pointing to a member of tenant A", () => InTenant(b.Org, async (d, ct) =>
{
    d.Add(new MemberRole { OrganizationId = b.Org, MemberId = a.Member, RoleId = viewer });
    await d.SaveChangesAsync(ct);
}));

// --- Audit log (AC-013). Tampering by the table owner is tested in Access.Tests.
const string AddEntry = "insert into audit_logs (id, organization_id, actor_type, action, target_type, correlation_id, data{0}) values (gen_random_uuid(), '{1}', 'system', 'x', 'x', 'x', '{{}}'{2}); select 1";
string Entry(string org, string column = "", string value = "") => string.Format(System.Globalization.CultureInfo.InvariantCulture, AddEntry, column, org, value);
Check.That(await Raw<int>("app", Entry(B), "app.tenant_id", B) == 1, "sm_app adds an entry");
Check.That(await Raw<long>("app", "select chain_seq from audit_logs order by created_at desc, id desc limit 1", "app.tenant_id", B) == 2, "entries are numbered per tenant");
await Fails(Denied, "audit entry for tenant A", () => Raw<int>("app", Entry(A), "app.tenant_id", B));
foreach (var (column, value) in new[] { ("chain_seq", "9"), ("prev_hash", "'x'"), ("hash", "'x'"), ("created_at", "'2020-01-01'") })
    await Fails(Denied, $"sm_app choosing {column}", () => Raw<int>("app", Entry(B, $", {column}", $", {value}"), "app.tenant_id", B));
foreach (var sql in new[] { "update audit_logs set action = 'y'", "delete from audit_logs", "truncate audit_logs", "alter table audit_logs disable trigger all", "create or replace function audit_log_hash(audit_logs) returns bytea language sql as 'select null::bytea'" })
    await Fails(Denied, $"sm_app: {sql}", () => Raw<int>("app", $"{sql}; select 1", "app.tenant_id", B));
foreach (var role in new[] { "auth", "ops" })
    await Fails(Denied, $"sm_{role} reading the audit log", () => Count(role, "audit_logs"));

// --- Assets
foreach (var sql in new[] { "delete from assets", "update asset_history set change = '{}'", "delete from asset_history" })
    await Fails(Denied, $"sm_app: {sql}", () => Raw<int>("app", $"{sql}; select 1", "app.tenant_id", B));
await Fails(CheckFailed, "criticality out of range", () => Raw<int>("app", "update assets set criticality = 6; select 1", "app.tenant_id", B));
var assetOfA = await Raw<Guid>("app", "select id from assets", "app.tenant_id", A);
await Fails(ForeignKey, "history for an asset of tenant A", () => InTenant(b.Org, async (d, ct) =>
{
    d.Add(new AssetHistory { OrganizationId = b.Org, AssetId = assetOfA, Action = AssetAction.Updated, Change = "{}" });
    await d.SaveChangesAsync(ct);
}));

// --- Idempotency keys: a stored result can be written once, never changed to point elsewhere
foreach (var sql in new[] { "update idempotency_keys set request_sha256 = '\\x00'", "update idempotency_keys set expires_at = now() + interval '1 year'", "update idempotency_keys set organization_id = organization_id" })
    await Fails(Denied, $"sm_app: {sql}", () => Raw<int>("app", $"{sql}; select 1", "app.tenant_id", B));
Check.That(await Raw<int>("app", "delete from idempotency_keys where organization_id = '" + A + "'; select count(*)::int from idempotency_keys", "app.tenant_id", B) == 1,
    "deleting keys of tenant A from tenant B changes nothing");
foreach (var role in new[] { "auth", "ops" })
    await Fails(Denied, $"sm_{role} reading idempotency keys", () => Count(role, "idempotency_keys"));

// --- Outbox and inbox
string Message(string org) => $"insert into outbox_messages (id, organization_id, message_type, payload, occurred_at) values (gen_random_uuid(), {org}, 'x.v1', '{{}}', now()); select 1";
string Handled(string org) => $"insert into inbox_messages (consumer, message_id, organization_id) values ('x', gen_random_uuid(), {org}) on conflict do nothing; select 1";
await InTenant(a.Org, async (d, ct) => { d.AddMessage(a.Org, "test", new AssetRegistered(assetOfA, "domain")); await d.SaveChangesAsync(ct); });
Check.That(await Raw<int>("app", Message($"'{B}'"), "app.tenant_id", B) == 1 && await Raw<int>("auth", Message("null")) == 1, "each application role adds its messages");
await Fails(Denied, "message for tenant A", () => Raw<int>("app", Message($"'{A}'"), "app.tenant_id", B));
await Fails(Denied, "platform message by sm_app", () => Raw<int>("app", Message("null"), "app.tenant_id", B));
await Fails(Denied, "tenant message by sm_auth", () => Raw<int>("auth", Message($"'{A}'")));
await Fails(Denied, "message created by sm_ops", () => Raw<int>("ops", Message("null")));
foreach (var role in new[] { "app", "auth" })
    foreach (var sql in new[] { "select 1 from outbox_messages", "update outbox_messages set published_at = now()", "delete from outbox_messages" })
        await Fails(Denied, $"sm_{role}: {sql}", () => Raw<int>(role, $"{sql}; select 1", "app.tenant_id", B));
Check.That(await Count("ops", "outbox_messages") == 3, "sm_ops sees the messages of all tenants and the platform");
await Fails(Denied, "sm_ops changing a message", () => Raw<int>("ops", "update outbox_messages set payload = '{}'; select 1"));
Check.That(await Raw<int>("app", Handled($"'{B}'"), "app.tenant_id", B) == 1 && await Raw<int>("ops", Handled("null")) == 1, "inbox entries of tenant and platform");
await Fails(Denied, "inbox entry for tenant A", () => Raw<int>("app", Handled($"'{A}'"), "app.tenant_id", B));
await Fails(Denied, "tenant inbox entry by sm_ops", () => Raw<int>("ops", Handled($"'{A}'")));
await Fails(Denied, "sm_app reading the inbox", () => Count("app", "inbox_messages", "app.tenant_id", B));
await Fails(Denied, "sm_app deleting inbox entries", () => Raw<int>("app", "delete from inbox_messages; select 1", "app.tenant_id", B));

// Custom roles do not exist in the application yet, so grant the right to create one only for this test.
await Raw<int>("migrator", "grant insert on public.roles to sm_app; select 1");
var customRole = new RoleDefinition { Key = "custom", Name = "Custom", OrganizationId = a.Org };
await InTenant(a.Org, async (d, ct) => { d.Add(customRole); await d.SaveChangesAsync(ct); });
await Fails(Denied, "a tenant creating a system role", () => InTenant(a.Org, async (d, ct) =>
{
    d.Add(new RoleDefinition { Key = "root", Name = "Root" });
    await d.SaveChangesAsync(ct);
}));
await Raw<int>("migrator", "revoke insert on public.roles from sm_app; select 1");
Check.That(await Count("app", "roles", "app.tenant_id", A) == 6 && await Count("app", "roles", "app.tenant_id", B) == 5, "custom role visible to its tenant only");
await Fails(Denied, "using a custom role of tenant A", () => InTenant(b.Org, async (d, ct) =>
{
    d.Add(new MemberRole { OrganizationId = b.Org, MemberId = b.Member, RoleId = customRole.Id });
    await d.SaveChangesAsync(ct);
}));

// --- Session behaviour on a pooled connection
await using (var db = Context("app"))
{
    var session = new TenantSession(db);
    Check.That(await session.RunAsync(a.Org, (d, ct) => d.Set<OrganizationMember>().CountAsync(ct)) == 1, "session for tenant A");
    Check.That(await Count("app", "organization_members") == 0, "reused connection keeps no tenant");
    try
    {
        await session.RunAsync<int>(a.Org, async (d, ct) =>
        {
            await d.Database.ExecuteSqlAsync($"update organizations set name = 'changed'", ct);
            throw new InvalidOperationException("stop");
        });
    }
    catch (InvalidOperationException) { }
    Check.That(db.CurrentOrganizationId is null && await Count("app", "organization_members") == 0, "failed session leaves no tenant");
    Check.That(await session.RunAsync(a.Org, (d, ct) => d.Set<Organization>().Select(o => o.Name).SingleAsync(ct)) == "tenant-a", "failed session is rolled back");
    await Fails(nameof(InvalidOperationException), "nested session", () =>
        session.RunAsync(a.Org, (_, _) => session.RunAsync(b.Org, (_, _) => Task.FromResult(0))));
    var stamps = await session.RunAsync(a.Org, async (d, ct) =>
    {
        var org = await d.Set<Organization>().SingleAsync(ct);
        var before = org.UpdatedAt;
        org.Name = "renamed";
        await d.SaveChangesAsync(ct);
        return (before, org.UpdatedAt);
    });
    Check.That(stamps.before > DateTimeOffset.UnixEpoch && stamps.UpdatedAt > stamps.before, "updated_at is maintained");
}

// --- Least privilege of the other roles
await Fails(Denied, "sm_app reading users", () => Count("app", "users"));
await Fails(Denied, "sm_app creating a table", () => Raw<int>("app", "create table public.x (id int); select 1"));
Check.That(await Count("auth", "organization_members", "app.user_id", ann.Id.ToString()) == 1, "sm_auth sees the user's memberships");
Check.That(await Raw<Guid>("auth", "select id from organizations", "app.user_id", ann.Id.ToString()) == a.Org, "sm_auth sees the user's organizations");
Check.That(await Count("auth", "organization_members") == 0 && await Count("auth", "invitations") == 0, "sm_auth without context sees nothing");
Check.That(await Raw<Guid>("auth", "select organization_id from invitations", "app.invitation_token_hash", "01ff") == a.Org, "sm_auth finds an invitation by token hash");
await Fails(Denied, "sm_auth changing memberships", () => Raw<int>("auth", "delete from organization_members; select 1"));
Check.That(await Count("ops", "organizations") == 2, "sm_ops lists tenants");
await Fails(Denied, "sm_ops reading members", () => Count("ops", "organization_members"));

// --- Constraints
await Fails(Unique, "same email in another case", async () =>
{
    await using var db = Context("auth");
    db.Add(new User { Email = "ANN@example.test", DisplayName = "x", SecurityStamp = "s" });
    await db.SaveChangesAsync();
});
await Fails(Unique, "second system role with the same key", () =>
    Raw<int>("migrator", "insert into roles (id, key, name) values (gen_random_uuid(), 'owner', 'x'); select 1"));
await Fails(CheckFailed, "unknown status", () => Raw<int>("auth", "update users set status = 'other'; select 1"));

return Check.Summary("Database");

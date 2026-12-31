using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <summary>
    /// Append-only log with one hash chain per organization. The trigger numbers, dates and hashes each row, so the
    /// application cannot choose these values. sm_app may read rows and add them, nothing else.
    /// </summary>
    public partial class AuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_type = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    target_type = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    correlation_id = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    chain_seq = table.Column<long>(type: "bigint", nullable: false),
                    prev_hash = table.Column<byte[]>(type: "bytea", nullable: true),
                    hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_logs", x => x.id);
                    table.CheckConstraint("ck_audit_logs_actor_type", "actor_type IN ('user', 'system')");
                    table.ForeignKey(
                        name: "fk_audit_logs_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_organization_id_chain_seq",
                schema: "public",
                table: "audit_logs",
                columns: new[] { "organization_id", "chain_seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_organization_id_created_at_id",
                schema: "public",
                table: "audit_logs",
                columns: new[] { "organization_id", "created_at", "id" });

            migrationBuilder.Sql("""
                -- Changing this function makes all existing rows look tampered with. A new column needs a second version.
                CREATE FUNCTION public.audit_log_hash(entry public.audit_logs) RETURNS bytea
                LANGUAGE sql STABLE SET search_path = '' AS $$
                  SELECT sha256(convert_to(jsonb_build_array(
                    entry.id, entry.organization_id, entry.chain_seq, encode(entry.prev_hash, 'hex'),
                    to_char(entry.created_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US'),
                    entry.actor_type, entry.actor_id, entry.action, entry.target_type, entry.target_id,
                    entry.correlation_id, entry.data)::text, 'UTF8'))
                $$;

                CREATE FUNCTION public.audit_log_append() RETURNS trigger
                LANGUAGE plpgsql SET search_path = '' AS $$
                DECLARE last public.audit_logs;
                BEGIN
                  -- One writer per organization at a time, until commit. Otherwise two rows could follow the same one.
                  PERFORM pg_advisory_xact_lock(hashtextextended('audit_logs:' || NEW.organization_id, 0));
                  SELECT * INTO last FROM public.audit_logs a
                    WHERE a.organization_id = NEW.organization_id ORDER BY a.chain_seq DESC LIMIT 1;
                  NEW.chain_seq := coalesce(last.chain_seq, 0) + 1;
                  NEW.prev_hash := last.hash;
                  NEW.created_at := greatest(clock_timestamp(), last.created_at);
                  NEW.hash := public.audit_log_hash(NEW);
                  RETURN NEW;
                END $$;
                CREATE TRIGGER audit_log_append BEFORE INSERT ON public.audit_logs
                  FOR EACH ROW EXECUTE FUNCTION public.audit_log_append();

                ALTER TABLE public.audit_logs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.audit_logs FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.audit_logs
                  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);

                GRANT SELECT ON public.audit_logs TO sm_app;
                GRANT INSERT (id, organization_id, actor_type, actor_id, action, target_type, target_id, correlation_id, data)
                  ON public.audit_logs TO sm_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER audit_log_append ON public.audit_logs;
                DROP FUNCTION public.audit_log_append();
                DROP FUNCTION public.audit_log_hash(public.audit_logs);
                """);

            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "public");
        }
    }
}

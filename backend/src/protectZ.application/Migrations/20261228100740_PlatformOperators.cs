using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOperators : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_audit_events",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    target_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ip = table.Column<IPAddress>(type: "inet", nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_audit_events", x => x.id);
                    table.CheckConstraint("ck_platform_audit_events_action", "action IN ('operator_granted', 'operator_revoked', 'user_disabled', 'user_enabled', 'user_unlocked', 'sessions_ended')");
                    table.ForeignKey(
                        name: "fk_platform_audit_events_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_platform_audit_events_users_target_user_id",
                        column: x => x.target_user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "platform_operators",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_operators", x => x.id);
                    table.ForeignKey(
                        name: "fk_platform_operators_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_platform_audit_events_actor_id",
                schema: "public",
                table: "platform_audit_events",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_platform_audit_events_target_user_id",
                schema: "public",
                table: "platform_audit_events",
                column: "target_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_platform_operators_user_id",
                schema: "public",
                table: "platform_operators",
                column: "user_id",
                unique: true);

            // Operators are granted with the migrator's login only; the API (sm_auth) can read the list but not change it.
            // The usage function runs as its owner, sm_migrator, sets the tenant for one organization at a time and returns
            // counts only. sm_ops, which lists organizations, may call it but still cannot read their rows.
            migrationBuilder.Sql("""
                GRANT SELECT ON public.platform_operators TO sm_auth;
                GRANT SELECT, INSERT ON public.platform_audit_events TO sm_auth;

                CREATE FUNCTION public.platform_organization_usage(ids uuid[])
                  RETURNS TABLE (organization_id uuid, members bigint, assets bigint)
                  LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                  previous text := current_setting('app.tenant_id', true);
                  org uuid;
                BEGIN
                  IF cardinality(ids) > 100 THEN RAISE EXCEPTION 'at most 100 organizations at a time'; END IF;
                  FOREACH org IN ARRAY coalesce(ids, '{}') LOOP
                    PERFORM set_config('app.tenant_id', org::text, true);
                    organization_id := org;
                    SELECT count(*) INTO members FROM public.organization_members m WHERE m.organization_id = org;
                    SELECT count(*) INTO assets FROM public.assets a WHERE a.organization_id = org AND a.archived_at IS NULL;
                    RETURN NEXT;
                  END LOOP;
                  PERFORM set_config('app.tenant_id', coalesce(previous, ''), true);
                END $$;
                REVOKE ALL ON FUNCTION public.platform_organization_usage(uuid[]) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION public.platform_organization_usage(uuid[]) TO sm_ops;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION public.platform_organization_usage(uuid[]);");

            migrationBuilder.DropTable(
                name: "platform_audit_events",
                schema: "public");

            migrationBuilder.DropTable(
                name: "platform_operators",
                schema: "public");
        }
    }
}

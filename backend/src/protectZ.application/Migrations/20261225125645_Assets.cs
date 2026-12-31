using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class Assets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asset_tags",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_tags", x => x.id);
                    table.UniqueConstraint("ak_asset_tags_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_asset_tags_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assets",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    canonical_key = table.Column<string>(type: "text", nullable: false),
                    criticality = table.Column<short>(type: "smallint", nullable: false),
                    classification = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assets", x => x.id);
                    table.UniqueConstraint("ak_assets_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_assets_classification", "classification IN ('public', 'internal', 'confidential', 'restricted')");
                    table.CheckConstraint("ck_assets_criticality", "criticality BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_assets_status", "status IN ('active', 'archived')");
                    table.CheckConstraint("ck_assets_type", "type IN ('domain', 'subdomain', 'ip_address', 'website', 'web_application', 'api', 'repository', 'server', 'cloud_resource', 'container', 'database', 'deployment_environment', 'monitored_directory')");
                    table.ForeignKey(
                        name: "fk_assets_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset_history",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    change = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_history", x => x.id);
                    table.CheckConstraint("ck_asset_history_action", "action IN ('registered', 'updated', 'archived', 'restored')");
                    table.ForeignKey(
                        name: "fk_asset_history_assets_organization_id_asset_id",
                        columns: x => new { x.organization_id, x.asset_id },
                        principalSchema: "public",
                        principalTable: "assets",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_history_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset_tag_mappings",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_tag_mappings", x => x.id);
                    table.UniqueConstraint("ak_asset_tag_mappings_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_asset_tag_mappings_asset_tags_organization_id_tag_id",
                        columns: x => new { x.organization_id, x.tag_id },
                        principalSchema: "public",
                        principalTable: "asset_tags",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_tag_mappings_assets_organization_id_asset_id",
                        columns: x => new { x.organization_id, x.asset_id },
                        principalSchema: "public",
                        principalTable: "assets",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_asset_history_actor_id",
                schema: "public",
                table: "asset_history",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_history_organization_id_asset_id_created_at_id",
                schema: "public",
                table: "asset_history",
                columns: new[] { "organization_id", "asset_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_asset_tag_mappings_organization_id_asset_id_tag_id",
                schema: "public",
                table: "asset_tag_mappings",
                columns: new[] { "organization_id", "asset_id", "tag_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_tag_mappings_organization_id_tag_id",
                schema: "public",
                table: "asset_tag_mappings",
                columns: new[] { "organization_id", "tag_id" });

            migrationBuilder.CreateIndex(
                name: "ix_asset_tags_organization_id_name",
                schema: "public",
                table: "asset_tags",
                columns: new[] { "organization_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_organization_id_created_at_id",
                schema: "public",
                table: "assets",
                columns: new[] { "organization_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_assets_organization_id_type_canonical_key",
                schema: "public",
                table: "assets",
                columns: new[] { "organization_id", "type", "canonical_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_organization_id_type_status",
                schema: "public",
                table: "assets",
                columns: new[] { "organization_id", "type", "status" });

            foreach (var table in new[] { "assets", "asset_tags", "asset_tag_mappings", "asset_history" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE public.{table} ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE public.{table} FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tenant_isolation ON public.{table}
                      USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                      WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                    """);
            }
            // Assets are archived, never deleted, and history is append-only.
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE ON public.assets TO sm_app;
                GRANT SELECT, INSERT ON public.asset_tags, public.asset_history TO sm_app;
                GRANT SELECT, INSERT, DELETE ON public.asset_tag_mappings TO sm_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_history",
                schema: "public");

            migrationBuilder.DropTable(
                name: "asset_tag_mappings",
                schema: "public");

            migrationBuilder.DropTable(
                name: "asset_tags",
                schema: "public");

            migrationBuilder.DropTable(
                name: "assets",
                schema: "public");
        }
    }
}

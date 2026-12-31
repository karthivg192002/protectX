using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <summary>
    /// Outbox and inbox. Rows without an organization belong to the platform. The application roles can only add messages;
    /// sm_ops sends and deletes them, for all tenants, but cannot create or change one.
    /// </summary>
    public partial class Messaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "public",
                columns: table => new
                {
                    consumer = table.Column<string>(type: "text", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.consumer, x.message_id });
                    table.ForeignKey(
                        name: "fk_inbox_messages_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    message_type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_outbox_messages_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_inbox_messages_organization_id",
                schema: "public",
                table: "inbox_messages",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_inbox_messages_processed_at",
                schema: "public",
                table: "inbox_messages",
                column: "processed_at");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_organization_id",
                schema: "public",
                table: "outbox_messages",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_published_at",
                schema: "public",
                table: "outbox_messages",
                column: "published_at");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_unpublished",
                schema: "public",
                table: "outbox_messages",
                column: "id",
                filter: "published_at IS NULL");

            migrationBuilder.Sql("""
                ALTER TABLE public.outbox_messages ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.outbox_messages FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.outbox_messages
                  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                CREATE POLICY platform_messages ON public.outbox_messages FOR INSERT TO sm_auth WITH CHECK (organization_id IS NULL);
                CREATE POLICY relay ON public.outbox_messages TO sm_ops USING (true);

                ALTER TABLE public.inbox_messages ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.inbox_messages FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.inbox_messages
                  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                CREATE POLICY platform_messages ON public.inbox_messages FOR INSERT TO sm_ops WITH CHECK (organization_id IS NULL);
                CREATE POLICY purge_read ON public.inbox_messages FOR SELECT TO sm_ops USING (true);
                CREATE POLICY purge ON public.inbox_messages FOR DELETE TO sm_ops USING (true);

                GRANT INSERT ON public.outbox_messages TO sm_app, sm_auth;
                GRANT SELECT, UPDATE (published_at), DELETE ON public.outbox_messages TO sm_ops;
                GRANT INSERT (consumer, message_id, organization_id) ON public.inbox_messages TO sm_app, sm_ops;
                GRANT SELECT (processed_at), DELETE ON public.inbox_messages TO sm_ops;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "public");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "public");
        }
    }
}

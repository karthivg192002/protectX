using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <summary>
    /// Results of requests sent with an Idempotency-Key (P1-05). Tenant data under forced row-level security; sm_app adds
    /// a key, stores its result once and deletes expired keys of the organization of its session.
    /// </summary>
    public partial class IdempotencyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "idempotency_keys",
                schema: "public",
                columns: table => new
                {
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    route = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    key = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    request_sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    response = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_keys", x => new { x.organization_id, x.user_id, x.route, x.key });
                    table.ForeignKey(
                        name: "fk_idempotency_keys_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_keys_organization_id_expires_at",
                schema: "public",
                table: "idempotency_keys",
                columns: new[] { "organization_id", "expires_at" });

            migrationBuilder.Sql("""
                ALTER TABLE public.idempotency_keys ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.idempotency_keys FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.idempotency_keys
                  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, DELETE, UPDATE (response) ON public.idempotency_keys TO sm_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "idempotency_keys",
                schema: "public");
        }
    }
}

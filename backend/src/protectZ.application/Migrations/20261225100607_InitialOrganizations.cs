using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class InitialOrganizations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "public");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:citext", ",,");

            migrationBuilder.CreateTable(
                name: "organizations",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    slug = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    settings = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_organizations", x => x.id);
                    table.CheckConstraint("ck_organizations_kind", "kind IN ('personal', 'organization')");
                    table.CheckConstraint("ck_organizations_status", "status IN ('active', 'pending_deletion')");
                });

            migrationBuilder.CreateTable(
                name: "permissions",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permissions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "citext", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    email_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    security_stamp = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_status", "status IN ('pending', 'active', 'disabled')");
                });

            migrationBuilder.CreateTable(
                name: "roles",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                    table.ForeignKey(
                        name: "fk_roles_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "organization_members",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_organization_members", x => x.id);
                    table.UniqueConstraint("ak_organization_members_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_organization_members_status", "status IN ('active', 'suspended')");
                    table.ForeignKey(
                        name: "fk_organization_members_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_organization_members_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invitations",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "citext", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invitations", x => x.id);
                    table.UniqueConstraint("ak_invitations_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_invitations_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invitations_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "public",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_permissions", x => x.id);
                    table.ForeignKey(
                        name: "fk_role_permissions_permissions_permission_id",
                        column: x => x.permission_id,
                        principalSchema: "public",
                        principalTable: "permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_role_permissions_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "public",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "member_roles",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_member_roles", x => x.id);
                    table.UniqueConstraint("ak_member_roles_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_member_roles_organization_members_organization_id_member_id",
                        columns: x => new { x.organization_id, x.member_id },
                        principalSchema: "public",
                        principalTable: "organization_members",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_member_roles_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "public",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "public",
                table: "permissions",
                columns: new[] { "id", "description", "key" },
                values: new object[,]
                {
                    { new Guid("49998b59-43f7-8283-a795-0bc9af86c9ca"), "Invite, change and remove members", "member.manage" },
                    { new Guid("7c333ecc-feeb-8536-a9b5-3fd272bde949"), "Approve integrity baselines", "baseline.approve" },
                    { new Guid("7ca3e708-1947-8115-b03e-0bc95b511bd1"), "Authorize active scans", "scan.authorize_active" },
                    { new Guid("7f0283b3-34d9-828a-8473-7c576546a017"), "Approve remediation actions", "action.approve" },
                    { new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), "View the organization", "org.read" },
                    { new Guid("8344bfb2-7a0b-8a22-9cd0-67c1a0813ae0"), "Change the organization profile and settings", "org.manage" },
                    { new Guid("9a01dfb6-70c6-8b27-b84e-8d9ea3823bc5"), "Create, change and archive assets", "asset.write" },
                    { new Guid("a83050bb-e9f9-8c3c-bcc5-a97c6e865c83"), "Run passive scans", "scan.run" },
                    { new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), "View members and roles", "member.read" },
                    { new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), "View assets", "asset.read" },
                    { new Guid("f2542bf9-4de1-8d78-9570-0e72f43d066c"), "Delete the organization or transfer ownership", "org.delete" },
                    { new Guid("f47be763-bf7f-8dc3-a78d-70b2f2bd4093"), "View the audit log", "audit.read" }
                });

            migrationBuilder.InsertData(
                schema: "public",
                table: "roles",
                columns: new[] { "id", "key", "name", "organization_id" },
                values: new object[,]
                {
                    { new Guid("330740e6-ccd9-8447-baf0-83dc42952333"), "analyst", "Analyst", null },
                    { new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e"), "admin", "Admin", null },
                    { new Guid("4e13a874-c5df-825f-a6c8-f963f7172906"), "owner", "Owner", null },
                    { new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995"), "developer", "Developer", null },
                    { new Guid("fb8cf4f2-4fcd-891a-8e89-5de6931ca2bc"), "viewer", "Viewer", null }
                });

            migrationBuilder.InsertData(
                schema: "public",
                table: "role_permissions",
                columns: new[] { "id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("04cfe38b-5e1b-87b6-a935-04c3e92e6fba"), new Guid("49998b59-43f7-8283-a795-0bc9af86c9ca"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("0893b5c5-3e41-8842-a302-e00754ea3886"), new Guid("7f0283b3-34d9-828a-8473-7c576546a017"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("0e23123b-8f88-8c1c-8cc1-b89642400291"), new Guid("7c333ecc-feeb-8536-a9b5-3fd272bde949"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("0edb1d89-203b-8527-878b-507a40545e65"), new Guid("f47be763-bf7f-8dc3-a78d-70b2f2bd4093"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("13bb51a4-db65-8d69-9e6d-16caaba2ae4e"), new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), new Guid("fb8cf4f2-4fcd-891a-8e89-5de6931ca2bc") },
                    { new Guid("153bd25b-eed3-8cc4-8ceb-9a1fdc6345a0"), new Guid("9a01dfb6-70c6-8b27-b84e-8d9ea3823bc5"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("15cc5942-fda7-8ed5-b3a2-2cb5cf0acb59"), new Guid("9a01dfb6-70c6-8b27-b84e-8d9ea3823bc5"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("1b634831-fc62-8815-9926-269af81c34f1"), new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995") },
                    { new Guid("1cc44860-d767-84ae-be08-d4e8b56c710a"), new Guid("7ca3e708-1947-8115-b03e-0bc95b511bd1"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("2f24bd1b-02c8-8827-a818-3580bd5e976d"), new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("327c7adb-c0e6-8cf3-ba5a-873fa0c3a8ff"), new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), new Guid("fb8cf4f2-4fcd-891a-8e89-5de6931ca2bc") },
                    { new Guid("364576b0-9b9b-8701-88a8-a67e05f2963a"), new Guid("a83050bb-e9f9-8c3c-bcc5-a97c6e865c83"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("375542f7-c308-8b2e-bd68-da01aadcd9a4"), new Guid("f2542bf9-4de1-8d78-9570-0e72f43d066c"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("3814e269-e06e-833f-9f5b-1acc44b8ed7b"), new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("49cb3bb6-b749-8ef7-8768-7c3946f90d63"), new Guid("a83050bb-e9f9-8c3c-bcc5-a97c6e865c83"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("4b2d2dce-6b2a-8c6b-9403-03aca98b8cdc"), new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("52e85b5e-5223-8ccd-a3fb-eb78980b8274"), new Guid("a83050bb-e9f9-8c3c-bcc5-a97c6e865c83"), new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995") },
                    { new Guid("5e861bea-fc2f-83cd-9bee-9c80fcd9bd64"), new Guid("9a01dfb6-70c6-8b27-b84e-8d9ea3823bc5"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("61c22d3a-3841-8a5e-8485-9bc8dd511d90"), new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("67cd1ae2-3bdb-8054-be5c-ae10ea929c5b"), new Guid("9a01dfb6-70c6-8b27-b84e-8d9ea3823bc5"), new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995") },
                    { new Guid("7fce296b-f8d2-85b4-ac4a-f2964e0973fd"), new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("8585d61a-72ea-88a3-997c-d631244810e0"), new Guid("f47be763-bf7f-8dc3-a78d-70b2f2bd4093"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("89d1a41f-338f-8113-b98d-4f50024e893d"), new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995") },
                    { new Guid("9503989a-303b-86b9-a625-da3888d424fe"), new Guid("8344bfb2-7a0b-8a22-9cd0-67c1a0813ae0"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("98903106-f34d-8370-b765-fcedf116c5d4"), new Guid("7c333ecc-feeb-8536-a9b5-3fd272bde949"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("a4dfc41f-fbf9-88e4-adfb-09560618ad64"), new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), new Guid("f68cf912-f01e-8628-a7d8-86dd80eb3995") },
                    { new Guid("aa416ab6-9658-8fa4-bbd7-a18ec8e6248d"), new Guid("49998b59-43f7-8283-a795-0bc9af86c9ca"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("b3e64e76-a9c7-8089-b449-77c7b29eedd8"), new Guid("7ca3e708-1947-8115-b03e-0bc95b511bd1"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("bd805155-65cb-8e5b-a8a2-74d20cc701cb"), new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("ca0901d8-382d-832c-b63a-eb75c14b6dad"), new Guid("a87a8eb4-f6c5-8501-971f-31aaebe3295d"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("d082fb79-79dd-88f5-9046-21429d9a5e34"), new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("da80a0f9-32b0-8343-b2f5-5a7e36a0f61c"), new Guid("f47be763-bf7f-8dc3-a78d-70b2f2bd4093"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("dfb68877-cd1b-8947-8b77-6bfa1b606c0d"), new Guid("821e9145-835b-866a-a31c-d567ec4871f7"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("eb0b726c-aa99-80b6-8e86-8f596535f2db"), new Guid("7f0283b3-34d9-828a-8473-7c576546a017"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("ec6c7b7e-a818-8583-9767-b51ff9cb483a"), new Guid("7c333ecc-feeb-8536-a9b5-3fd272bde949"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("ed1a5e93-be79-8599-873b-9d23f62a9917"), new Guid("a83050bb-e9f9-8c3c-bcc5-a97c6e865c83"), new Guid("330740e6-ccd9-8447-baf0-83dc42952333") },
                    { new Guid("f3f5584d-363e-8050-93e2-3dc250c898ad"), new Guid("7f0283b3-34d9-828a-8473-7c576546a017"), new Guid("4e13a874-c5df-825f-a6c8-f963f7172906") },
                    { new Guid("f76c1228-6ec3-82cf-8cec-0a008b9e4410"), new Guid("8344bfb2-7a0b-8a22-9cd0-67c1a0813ae0"), new Guid("34871f10-8738-8ac4-9ba7-57acfb80e70e") },
                    { new Guid("ffd71797-b139-8256-8bd0-ffff40b95863"), new Guid("bc949e60-5edd-82fd-8636-6ceb34421850"), new Guid("fb8cf4f2-4fcd-891a-8e89-5de6931ca2bc") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_invitations_organization_id_email",
                schema: "public",
                table: "invitations",
                columns: new[] { "organization_id", "email" });

            migrationBuilder.CreateIndex(
                name: "ix_invitations_role_id",
                schema: "public",
                table: "invitations",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_invitations_token_hash",
                schema: "public",
                table: "invitations",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_member_roles_organization_id_member_id_role_id",
                schema: "public",
                table: "member_roles",
                columns: new[] { "organization_id", "member_id", "role_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_member_roles_role_id",
                schema: "public",
                table: "member_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_members_organization_id_user_id",
                schema: "public",
                table: "organization_members",
                columns: new[] { "organization_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_organization_members_user_id",
                schema: "public",
                table: "organization_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_organizations_slug",
                schema: "public",
                table: "organizations",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_permissions_key",
                schema: "public",
                table: "permissions",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_permission_id",
                schema: "public",
                table: "role_permissions",
                column: "permission_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_role_id_permission_id",
                schema: "public",
                table: "role_permissions",
                columns: new[] { "role_id", "permission_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roles_organization_id_key",
                schema: "public",
                table: "roles",
                columns: new[] { "organization_id", "key" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                schema: "public",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invitations",
                schema: "public");

            migrationBuilder.DropTable(
                name: "member_roles",
                schema: "public");

            migrationBuilder.DropTable(
                name: "role_permissions",
                schema: "public");

            migrationBuilder.DropTable(
                name: "organization_members",
                schema: "public");

            migrationBuilder.DropTable(
                name: "permissions",
                schema: "public");

            migrationBuilder.DropTable(
                name: "roles",
                schema: "public");

            migrationBuilder.DropTable(
                name: "users",
                schema: "public");

            migrationBuilder.DropTable(
                name: "organizations",
                schema: "public");
        }
    }
}

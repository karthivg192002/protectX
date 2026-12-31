using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class MfaAndPasswordReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_tokens_purpose",
                schema: "public",
                table: "user_tokens");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mfa_verified_at",
                schema: "public",
                table: "user_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_mfa_methods",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    secret_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    pending_secret_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_used_step = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_mfa_methods", x => x.id);
                    table.CheckConstraint("ck_user_mfa_methods_type", "type IN ('totp')");
                    table.ForeignKey(
                        name: "fk_user_mfa_methods_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_recovery_codes",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_recovery_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_recovery_codes_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_tokens_purpose",
                schema: "public",
                table: "user_tokens",
                sql: "purpose IN ('verify_email', 'password_reset', 'mfa_challenge')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events",
                sql: "event IN ('registration_requested', 'registration_throttled', 'email_verified', 'login_succeeded', 'login_failed', 'login_locked', 'refresh_token_reused', 'session_revoked', 'password_reset_requested', 'password_reset_throttled', 'password_reset', 'mfa_enabled', 'mfa_failed', 'recovery_code_used')");

            migrationBuilder.CreateIndex(
                name: "ix_user_mfa_methods_user_id_type",
                schema: "public",
                table: "user_mfa_methods",
                columns: new[] { "user_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_recovery_codes_user_id_code_hash",
                schema: "public",
                table: "user_recovery_codes",
                columns: new[] { "user_id", "code_hash" },
                unique: true);

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE ON public.user_mfa_methods, public.user_recovery_codes TO sm_auth;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_mfa_methods",
                schema: "public");

            migrationBuilder.DropTable(
                name: "user_recovery_codes",
                schema: "public");

            migrationBuilder.DropCheckConstraint(
                name: "ck_user_tokens_purpose",
                schema: "public",
                table: "user_tokens");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events");

            migrationBuilder.DropColumn(
                name: "mfa_verified_at",
                schema: "public",
                table: "user_sessions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_tokens_purpose",
                schema: "public",
                table: "user_tokens",
                sql: "purpose IN ('verify_email')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events",
                sql: "event IN ('registration_requested', 'registration_throttled', 'email_verified', 'login_succeeded', 'login_failed', 'login_locked', 'refresh_token_reused', 'session_revoked')");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class SignInLockout : Migration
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
                name: "failure_window_started_at",
                schema: "public",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sign_in_failures",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                    failures = table.Column<int>(type: "integer", nullable: false),
                    window_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sign_in_failures", x => x.id);
                    table.ForeignKey(
                        name: "fk_sign_in_failures_users_user_id",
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
                sql: "purpose IN ('verify_email', 'password_reset', 'mfa_challenge', 'account_unlock')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events",
                sql: "event IN ('registration_requested', 'registration_throttled', 'email_verified', 'login_succeeded', 'login_failed', 'login_locked', 'refresh_token_reused', 'session_revoked', 'password_reset_requested', 'password_reset_throttled', 'password_reset', 'mfa_enabled', 'mfa_failed', 'recovery_code_used', 'account_locked', 'account_unlocked')");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_failures_user_id_client",
                schema: "public",
                table: "sign_in_failures",
                columns: new[] { "user_id", "client" },
                unique: true);

            // Counts from the old rule never expired; under the new one they are in a time window.
            migrationBuilder.Sql("""
                UPDATE public.users SET failed_login_count = 0, locked_until = NULL;
                GRANT SELECT, INSERT, UPDATE, DELETE ON public.sign_in_failures TO sm_auth;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sign_in_failures",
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
                name: "failure_window_started_at",
                schema: "public",
                table: "users");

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
        }
    }
}

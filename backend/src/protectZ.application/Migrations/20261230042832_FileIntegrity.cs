using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class FileIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_enrollment_tokens",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_enrollment_tokens", x => x.id);
                    table.UniqueConstraint("ak_agent_enrollment_tokens_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_agent_enrollment_tokens_assets_organization_id_asset_id",
                        columns: x => new { x.organization_id, x.asset_id },
                        principalSchema: "public",
                        principalTable: "assets",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_agent_enrollment_tokens_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agents",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    host_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    platform = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    binary_sha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    last_heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false),
                    last_request_time = table.Column<long>(type: "bigint", nullable: false),
                    config_version = table.Column<int>(type: "integer", nullable: false),
                    resync_id = table.Column<Guid>(type: "uuid", nullable: true),
                    queued_events = table.Column<int>(type: "integer", nullable: false),
                    skipped_files = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agents", x => x.id);
                    table.UniqueConstraint("ak_agents_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_agents_platform", "platform IN ('linux', 'windows')");
                    table.CheckConstraint("ck_agents_status", "status IN ('active', 'silent', 'revoked')");
                    table.ForeignKey(
                        name: "fk_agents_assets_organization_id_asset_id",
                        columns: x => new { x.organization_id, x.asset_id },
                        principalSchema: "public",
                        principalTable: "assets",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_preferences",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    in_app = table.Column<bool>(type: "boolean", nullable: false),
                    email = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_preferences", x => x.id);
                    table.UniqueConstraint("ak_notification_preferences_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_notification_preferences_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notification_preferences_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alert_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    severity = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    emailed = table.Column<bool>(type: "boolean", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.UniqueConstraint("ak_notifications_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_notifications_severity", "severity IN ('info', 'warning', 'critical')");
                    table.ForeignKey(
                        name: "fk_notifications_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "public",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notifications_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agent_certificates",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    thumbprint = table.Column<byte[]>(type: "bytea", nullable: false),
                    public_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    not_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_certificates", x => x.id);
                    table.UniqueConstraint("ak_agent_certificates_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_agent_certificates_agents_organization_id_agent_id",
                        columns: x => new { x.organization_id, x.agent_id },
                        principalSchema: "public",
                        principalTable: "agents",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agent_event_batches",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_sequence = table.Column<long>(type: "bigint", nullable: false),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false),
                    events = table.Column<string>(type: "jsonb", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_event_batches", x => x.id);
                    table.ForeignKey(
                        name: "fk_agent_event_batches_agents_organization_id_agent_id",
                        columns: x => new { x.organization_id, x.agent_id },
                        principalSchema: "public",
                        principalTable: "agents",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "monitored_directories",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    exclude = table.Column<List<string>>(type: "text[]", nullable: false),
                    changing = table.Column<List<string>>(type: "text[]", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    status_detail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    first_scan_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_scan_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitored_directories", x => x.id);
                    table.UniqueConstraint("ak_monitored_directories_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_monitored_directories_status", "status IN ('pending', 'monitoring', 'refused', 'error')");
                    table.ForeignKey(
                        name: "fk_monitored_directories_agents_organization_id_agent_id",
                        columns: x => new { x.organization_id, x.agent_id },
                        principalSchema: "public",
                        principalTable: "agents",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "file_change_events",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    directory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    change_type = table.Column<string>(type: "text", nullable: false),
                    classification = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    changing_path = table.Column<bool>(type: "boolean", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    old_sha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    new_sha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    old_size = table.Column<long>(type: "bigint", nullable: true),
                    new_size = table.Column<long>(type: "bigint", nullable: true),
                    old_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    new_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    old_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    new_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_change_events", x => x.id);
                    table.UniqueConstraint("ak_file_change_events_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_file_change_events_change_type", "change_type IN ('created', 'modified', 'metadata', 'deleted')");
                    table.CheckConstraint("ck_file_change_events_classification", "classification IN ('approved', 'unexpected', 'suspicious', 'confirmed_malicious')");
                    table.ForeignKey(
                        name: "fk_file_change_events_agents_organization_id_agent_id",
                        columns: x => new { x.organization_id, x.agent_id },
                        principalSchema: "public",
                        principalTable: "agents",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_change_events_monitored_directories_organization_id_di",
                        columns: x => new { x.organization_id, x.directory_id },
                        principalSchema: "public",
                        principalTable: "monitored_directories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_change_events_users_decided_by",
                        column: x => x.decided_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integrity_baselines",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    directory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    files = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrity_baselines", x => x.id);
                    table.UniqueConstraint("ak_integrity_baselines_organization_id_id", x => new { x.organization_id, x.id });
                    table.CheckConstraint("ck_integrity_baselines_status", "status IN ('trusted', 'superseded')");
                    table.ForeignKey(
                        name: "fk_integrity_baselines_monitored_directories_organization_id_d",
                        columns: x => new { x.organization_id, x.directory_id },
                        principalSchema: "public",
                        principalTable: "monitored_directories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integrity_baselines_users_approved_by",
                        column: x => x.approved_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "monitored_files",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    directory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    last_scan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitored_files", x => x.id);
                    table.UniqueConstraint("ak_monitored_files_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "fk_monitored_files_monitored_directories_organization_id_direc",
                        columns: x => new { x.organization_id, x.directory_id },
                        principalSchema: "public",
                        principalTable: "monitored_directories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "file_approvals",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    change_id = table.Column<Guid>(type: "uuid", nullable: false),
                    directory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_approvals", x => x.id);
                    table.ForeignKey(
                        name: "fk_file_approvals_file_change_events_organization_id_change_id",
                        columns: x => new { x.organization_id, x.change_id },
                        principalSchema: "public",
                        principalTable: "file_change_events",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_approvals_monitored_directories_organization_id_direct",
                        columns: x => new { x.organization_id, x.directory_id },
                        principalSchema: "public",
                        principalTable: "monitored_directories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_approvals_users_approved_by",
                        column: x => x.approved_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integrity_baseline_files",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    baseline_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrity_baseline_files", x => x.id);
                    table.ForeignKey(
                        name: "fk_integrity_baseline_files_integrity_baselines_organization_i",
                        columns: x => new { x.organization_id, x.baseline_id },
                        principalSchema: "public",
                        principalTable: "integrity_baselines",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_certificates_organization_id_agent_id",
                schema: "public",
                table: "agent_certificates",
                columns: new[] { "organization_id", "agent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_certificates_thumbprint",
                schema: "public",
                table: "agent_certificates",
                column: "thumbprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_created_by",
                schema: "public",
                table: "agent_enrollment_tokens",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_organization_id_asset_id",
                schema: "public",
                table: "agent_enrollment_tokens",
                columns: new[] { "organization_id", "asset_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_token_hash",
                schema: "public",
                table: "agent_enrollment_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_event_batches_organization_id_processed_at",
                schema: "public",
                table: "agent_event_batches",
                columns: new[] { "organization_id", "processed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_event_batches_waiting",
                schema: "public",
                table: "agent_event_batches",
                columns: new[] { "organization_id", "agent_id", "created_at" },
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agents_organization_id_asset_id",
                schema: "public",
                table: "agents",
                columns: new[] { "organization_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agents_organization_id_status_last_heartbeat_at",
                schema: "public",
                table: "agents",
                columns: new[] { "organization_id", "status", "last_heartbeat_at" });

            migrationBuilder.CreateIndex(
                name: "ix_file_approvals_approved_by",
                schema: "public",
                table: "file_approvals",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_file_approvals_organization_id_change_id",
                schema: "public",
                table: "file_approvals",
                columns: new[] { "organization_id", "change_id" });

            migrationBuilder.CreateIndex(
                name: "ix_file_approvals_organization_id_directory_id_path_created_at",
                schema: "public",
                table: "file_approvals",
                columns: new[] { "organization_id", "directory_id", "path", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_file_change_events_decided_by",
                schema: "public",
                table: "file_change_events",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "ix_file_change_events_open",
                schema: "public",
                table: "file_change_events",
                columns: new[] { "organization_id", "directory_id", "created_at", "id" },
                filter: "classification <> 'approved'");

            migrationBuilder.CreateIndex(
                name: "ix_file_change_events_organization_id_agent_id",
                schema: "public",
                table: "file_change_events",
                columns: new[] { "organization_id", "agent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_file_change_events_organization_id_created_at_id",
                schema: "public",
                table: "file_change_events",
                columns: new[] { "organization_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_file_change_events_organization_id_directory_id_path_create",
                schema: "public",
                table: "file_change_events",
                columns: new[] { "organization_id", "directory_id", "path", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_integrity_baseline_files_organization_id_baseline_id_path",
                schema: "public",
                table: "integrity_baseline_files",
                columns: new[] { "organization_id", "baseline_id", "path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_integrity_baselines_approved_by",
                schema: "public",
                table: "integrity_baselines",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_integrity_baselines_organization_id_directory_id_version",
                schema: "public",
                table: "integrity_baselines",
                columns: new[] { "organization_id", "directory_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_integrity_baselines_trusted",
                schema: "public",
                table: "integrity_baselines",
                columns: new[] { "organization_id", "directory_id" },
                unique: true,
                filter: "status = 'trusted'");

            migrationBuilder.CreateIndex(
                name: "ix_monitored_directories_organization_id_agent_id_path",
                schema: "public",
                table: "monitored_directories",
                columns: new[] { "organization_id", "agent_id", "path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_monitored_files_organization_id_directory_id_path",
                schema: "public",
                table: "monitored_files",
                columns: new[] { "organization_id", "directory_id", "path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_preferences_organization_id_user_id",
                schema: "public",
                table: "notification_preferences",
                columns: new[] { "organization_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_preferences_user_id",
                schema: "public",
                table: "notification_preferences",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_organization_id_user_id_alert_id",
                schema: "public",
                table: "notifications",
                columns: new[] { "organization_id", "user_id", "alert_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notifications_organization_id_user_id_created_at_id",
                schema: "public",
                table: "notifications",
                columns: new[] { "organization_id", "user_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_user_id",
                schema: "public",
                table: "notifications",
                column: "user_id");

            // The state of files and the queue can change; approved baselines, approvals and what a change was cannot.
            migrationBuilder.Sql("""
                DO $$ DECLARE t text; BEGIN
                  FOREACH t IN ARRAY ARRAY['agents', 'agent_enrollment_tokens', 'agent_certificates', 'agent_event_batches', 'monitored_directories',
                    'monitored_files', 'integrity_baselines', 'integrity_baseline_files', 'file_change_events', 'file_approvals', 'notifications',
                    'notification_preferences'] LOOP
                    EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY, FORCE ROW LEVEL SECURITY', t);
                    EXECUTE format($p$CREATE POLICY tenant_isolation ON public.%I TO sm_app, sm_migrator
                      USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                      WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)$p$, t);
                    EXECUTE format('GRANT SELECT, INSERT ON public.%I TO sm_app', t);
                  END LOOP;
                END $$;
                GRANT UPDATE ON public.agents, public.monitored_directories, public.monitored_files, public.notification_preferences TO sm_app;
                GRANT UPDATE (used_at, expires_at, updated_at) ON public.agent_enrollment_tokens TO sm_app;
                GRANT UPDATE (revoked_at, updated_at) ON public.agent_certificates TO sm_app;
                GRANT UPDATE (processed_at, events) ON public.agent_event_batches TO sm_app;
                GRANT UPDATE (status, updated_at) ON public.integrity_baselines TO sm_app;
                GRANT UPDATE (classification, decided_by, decided_at, decision_note, updated_at) ON public.file_change_events TO sm_app;
                GRANT UPDATE (read_at, updated_at) ON public.notifications TO sm_app;
                GRANT DELETE ON public.agent_event_batches, public.monitored_files TO sm_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_certificates",
                schema: "public");

            migrationBuilder.DropTable(
                name: "agent_enrollment_tokens",
                schema: "public");

            migrationBuilder.DropTable(
                name: "agent_event_batches",
                schema: "public");

            migrationBuilder.DropTable(
                name: "file_approvals",
                schema: "public");

            migrationBuilder.DropTable(
                name: "integrity_baseline_files",
                schema: "public");

            migrationBuilder.DropTable(
                name: "monitored_files",
                schema: "public");

            migrationBuilder.DropTable(
                name: "notification_preferences",
                schema: "public");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "public");

            migrationBuilder.DropTable(
                name: "file_change_events",
                schema: "public");

            migrationBuilder.DropTable(
                name: "integrity_baselines",
                schema: "public");

            migrationBuilder.DropTable(
                name: "monitored_directories",
                schema: "public");

            migrationBuilder.DropTable(
                name: "agents",
                schema: "public");
        }
    }
}

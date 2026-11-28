using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Платформа (пакет 3.10): сповіщення моніторингу, копії БД і архів аудиту, журнал оновлень, звернення до підтримки, облік використання,
    /// боти підтримки, звірка парку приладів, запуски й відповідності міграції з TerraLab.</summary>
    public partial class _0045_platform : Migration
    {
        private static readonly string[] TenantTables =
        {
            "lab_audit_log_archive",
            "lab_db_backup",
            "lab_fleet_check",
            "lab_migration_map",
            "lab_migration_run",
            "lab_monitoring_alert",
            "lab_support_bot_chat",
            "lab_support_bot_message",
            "lab_support_request",
            "lab_system_update",
            "lab_usage_daily"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_audit_log_archive",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    before_json = table.Column<string>(type: "text", nullable: true),
                    after_json = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    comment = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    archived_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_audit_log_archive", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_db_backup",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    table_count = table.Column<int>(type: "integer", nullable: false),
                    row_count = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    app_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    verified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    verify_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    verify_tables = table.Column<int>(type: "integer", nullable: true),
                    verify_rows = table.Column<long>(type: "bigint", nullable: true),
                    verify_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_db_backup", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_fleet_check",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    devices_count = table.Column<int>(type: "integer", nullable: false),
                    profile_found_count = table.Column<int>(type: "integer", nullable: false),
                    no_profile_count = table.Column<int>(type: "integer", nullable: false),
                    needs_usb_count = table.Column<int>(type: "integer", nullable: false),
                    result_json = table.Column<string>(type: "text", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_fleet_check", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_migration_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_system = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    target_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    run_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_migration_map", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_migration_run",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_system = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    source_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    totals_json = table.Column<string>(type: "text", nullable: false),
                    report_json = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    initiated_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_migration_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_monitoring_alert",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    object_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    object_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    message = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    value = table.Column<long>(type: "bigint", nullable: true),
                    raised_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    last_seen_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    resolved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    acknowledged_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    acknowledged_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    notify_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    notify_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_monitoring_alert", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_support_bot_chat",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_chat_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    display_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_message_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_support_bot_chat", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_support_bot_message",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    chat_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    direction = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    external_message_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    delivery_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_support_bot_message", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_support_request",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    app_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    browser = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    recent_errors = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    phone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    contact_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    author_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    author_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    response_due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    delivery_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    delivery_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    support_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    responded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_support_request", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_system_update",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    from_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    package_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    package_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    backup_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    changes_text = table.Column<string>(type: "text", nullable: true),
                    migrations_text = table.Column<string>(type: "text", nullable: true),
                    snapshot_before_json = table.Column<string>(type: "text", nullable: true),
                    snapshot_after_json = table.Column<string>(type: "text", nullable: true),
                    data_preserved = table.Column<bool>(type: "boolean", nullable: true),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_system_update", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_usage_daily",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    day = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    peak_concurrent = table.Column<int>(type: "integer", nullable: false),
                    distinct_users = table.Column<int>(type: "integer", nullable: false),
                    requests = table.Column<long>(type: "bigint", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_usage_daily", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_audit_log_archive_tenant_id_at",
                table: "lab_audit_log_archive",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_db_backup_tenant_id_created_on",
                table: "lab_db_backup",
                columns: new[] { "tenant_id", "created_on" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_fleet_check_tenant_id",
                table: "lab_fleet_check",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_migration_map_tenant_id_source_system_entity_type_source_key",
                table: "lab_migration_map",
                columns: new[] { "tenant_id", "source_system", "entity_type", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_migration_run_tenant_id_started_at",
                table: "lab_migration_run",
                columns: new[] { "tenant_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_monitoring_alert_tenant_id_kind_object_id_resolved_at",
                table: "lab_monitoring_alert",
                columns: new[] { "tenant_id", "kind", "object_id", "resolved_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_monitoring_alert_tenant_id_raised_at",
                table: "lab_monitoring_alert",
                columns: new[] { "tenant_id", "raised_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_support_bot_chat_tenant_id_channel_external_chat_id",
                table: "lab_support_bot_chat",
                columns: new[] { "tenant_id", "channel", "external_chat_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_support_bot_message_tenant_id_channel_direction_external_message_id",
                table: "lab_support_bot_message",
                columns: new[] { "tenant_id", "channel", "direction", "external_message_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_support_bot_message_tenant_id_request_id",
                table: "lab_support_bot_message",
                columns: new[] { "tenant_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_support_request_tenant_id_number",
                table: "lab_support_request",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_support_request_tenant_id_status_created_on",
                table: "lab_support_request",
                columns: new[] { "tenant_id", "status", "created_on" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_system_update_tenant_id_started_at",
                table: "lab_system_update",
                columns: new[] { "tenant_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_usage_daily_tenant_id_day",
                table: "lab_usage_daily",
                columns: new[] { "tenant_id", "day" },
                unique: true);

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_audit_log_archive");

            migrationBuilder.DropTable(
                name: "lab_db_backup");

            migrationBuilder.DropTable(
                name: "lab_fleet_check");

            migrationBuilder.DropTable(
                name: "lab_migration_map");

            migrationBuilder.DropTable(
                name: "lab_migration_run");

            migrationBuilder.DropTable(
                name: "lab_monitoring_alert");

            migrationBuilder.DropTable(
                name: "lab_support_bot_chat");

            migrationBuilder.DropTable(
                name: "lab_support_bot_message");

            migrationBuilder.DropTable(
                name: "lab_support_request");

            migrationBuilder.DropTable(
                name: "lab_system_update");

            migrationBuilder.DropTable(
                name: "lab_usage_daily");
        }
    }
}

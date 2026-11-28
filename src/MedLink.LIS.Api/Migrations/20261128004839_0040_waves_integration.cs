using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0040_waves_integration : Migration
    {
        private static readonly string[] TenantTables =
        {
            "lab_audit_log_archive",
            "lab_collection_point_profile",
            "lab_courier_scan",
            "lab_db_backup",
            "lab_discount",
            "lab_downtime_incident",
            "lab_ehealth_party_map",
            "lab_fleet_check",
            "lab_mail_attachment",
            "lab_mail_card",
            "lab_mail_reply",
            "lab_migration_map",
            "lab_migration_run",
            "lab_monitoring_alert",
            "lab_offline_sync",
            "lab_order_discount",
            "lab_reserve_barcode_range",
            "lab_resource_rate",
            "lab_route_deviation",
            "lab_route_map",
            "lab_route_step",
            "lab_sample_disposal_act",
            "lab_sample_retention_policy",
            "lab_service_resource",
            "lab_support_bot_chat",
            "lab_support_bot_message",
            "lab_support_request",
            "lab_system_update",
            "lab_usage_daily",
            "lab_work_rack",
            "lab_work_rack_position",
        };

/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "annual_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "credit_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "credit_limit_mode",
                table: "lab_payer",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "WARN");

            migrationBuilder.AddColumn<decimal>(
                name: "visit_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_payer_id",
                table: "lab_patient_notification",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "collection_point_id",
                table: "lab_order_sample",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_reserve_barcode",
                table: "lab_order_sample",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "backdated_reason",
                table: "lab_order",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                table: "lab_order",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "is_backdated",
                table: "lab_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "limit_excess_amount",
                table: "lab_order",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                table: "lab_courier_checkpoint",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                table: "lab_courier_checkpoint",
                type: "double precision",
                nullable: true);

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
                name: "lab_collection_point_profile",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    division_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    work_schedule = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    responsible_nurse_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    courier_route_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    default_tube_set_json = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_collection_point_profile", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_collection_point_profile_courier_route_id",
                        column: x => x.courier_route_id,
                        principalTable: "lab_courier_route",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_collection_point_profile_division_id",
                        column: x => x.division_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_courier_scan",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_event_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    department_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    manifest_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    checkpoint_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    latitude = table.Column<double>(type: "double precision", nullable: true),
                    longitude = table.Column<double>(type: "double precision", nullable: true),
                    accuracy_m = table.Column<double>(type: "double precision", nullable: true),
                    temperature = table.Column<double>(type: "double precision", nullable: true),
                    scanned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    synced_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    courier_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    device_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    message = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_courier_scan", x => x.id);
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
                name: "lab_discount",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    promo_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    valid_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    valid_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    max_uses = table.Column<int>(type: "integer", nullable: true),
                    used_count = table.Column<int>(type: "integer", nullable: false),
                    requires_document = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_discount", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_downtime_incident",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reconciled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reconciled_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reconcile_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    summary_json = table.Column<string>(type: "text", nullable: true),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_downtime_incident", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_ehealth_party_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    local_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    matched_by = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_ehealth_party_map", x => x.id);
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
                name: "lab_mail_card",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    message_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    from_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    from_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    subject = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    body_text = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    assignee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    payer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mail_card", x => x.id);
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
                name: "lab_offline_sync",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    message = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    conflict_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    payload_json = table.Column<string>(type: "text", nullable: true),
                    client_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    resolved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    resolved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_offline_sync", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_order_discount",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    discount_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    fixed_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    document_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    granted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    granted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_order_discount", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_reserve_barcode_range",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    division_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    range_from = table.Column<long>(type: "bigint", nullable: false),
                    range_to = table.Column<long>(type: "bigint", nullable: false),
                    digits = table.Column<int>(type: "integer", nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    issued_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    issued_to = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_reserve_barcode_range", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_reserve_barcode_range_division_id",
                        column: x => x.division_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_resource_rate",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_resource_rate", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_route_deviation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    route_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    stage_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    detected_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    minutes_over = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    executor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    escalation_level = table.Column<int>(type: "integer", nullable: false),
                    escalated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    escalated_to_role = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    resolved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_route_deviation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_route_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    section_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    escalation_minutes = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_route_map", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_route_step",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    route_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    stage_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    role_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    competency_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    competency_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    alt_analyzer_ids = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    norm_minutes = table.Column<int>(type: "integer", nullable: false),
                    norm_wait_minutes = table.Column<int>(type: "integer", nullable: false),
                    tolerance_minutes = table.Column<int>(type: "integer", nullable: false),
                    checklist_json = table.Column<string>(type: "text", nullable: false),
                    reactions_json = table.Column<string>(type: "text", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_route_step", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_sample_disposal_act",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    act_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    composed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    items_count = table.Column<int>(type: "integer", nullable: false),
                    method = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    items_json = table.Column<string>(type: "text", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_sample_disposal_act", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_sample_retention_policy",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    section_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    biomaterial_type_id = table.Column<int>(type: "integer", nullable: true),
                    retention_days = table.Column<int>(type: "integer", nullable: false),
                    storage_temperature = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_sample_retention_policy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_service_resource",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resource_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    competency_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    competency_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    minutes = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    positions_per_series = table.Column<int>(type: "integer", nullable: false),
                    conditions = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_service_resource", x => x.id);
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

            migrationBuilder.CreateTable(
                name: "lab_work_rack",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    department_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    positions_count = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_work_rack", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_mail_attachment",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    card_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mail_attachment", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_mail_attachment_card_id",
                        column: x => x.card_id,
                        principalTable: "lab_mail_card",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_mail_reply",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    card_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    to_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    subject = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    sent_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mail_reply", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_mail_reply_card_id",
                        column: x => x.card_id,
                        principalTable: "lab_mail_card",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_work_rack_position",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rack_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    placed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    placed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    released_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_work_rack_position", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_work_rack_position_rack_id",
                        column: x => x.rack_id,
                        principalTable: "lab_work_rack",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_work_rack_position_sample_id",
                        column: x => x.sample_id,
                        principalTable: "lab_order_sample",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_audit_log_archive_tenant_id_at",
                table: "lab_audit_log_archive",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_collection_point_profile_courier_route_id",
                table: "lab_collection_point_profile",
                column: "courier_route_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_collection_point_profile_division_id",
                table: "lab_collection_point_profile",
                column: "division_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_collection_point_profile_tenant_id",
                table: "lab_collection_point_profile",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_scan_tenant_id_client_event_id",
                table: "lab_courier_scan",
                columns: new[] { "tenant_id", "client_event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_scan_tenant_id_scanned_at",
                table: "lab_courier_scan",
                columns: new[] { "tenant_id", "scanned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_db_backup_tenant_id_created_on",
                table: "lab_db_backup",
                columns: new[] { "tenant_id", "created_on" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_discount_tenant_id_code",
                table: "lab_discount",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_discount_tenant_id_promo_code",
                table: "lab_discount",
                columns: new[] { "tenant_id", "promo_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_downtime_incident_tenant_id_started_at",
                table: "lab_downtime_incident",
                columns: new[] { "tenant_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_party_map_tenant_id_kind_ehealth_id",
                table: "lab_ehealth_party_map",
                columns: new[] { "tenant_id", "kind", "ehealth_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_fleet_check_tenant_id",
                table: "lab_fleet_check",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_attachment_card_id",
                table: "lab_mail_attachment",
                column: "card_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_attachment_tenant_id",
                table: "lab_mail_attachment",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_card_tenant_id_message_id",
                table: "lab_mail_card",
                columns: new[] { "tenant_id", "message_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_card_tenant_id_status_received_at",
                table: "lab_mail_card",
                columns: new[] { "tenant_id", "status", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_reply_card_id",
                table: "lab_mail_reply",
                column: "card_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mail_reply_tenant_id",
                table: "lab_mail_reply",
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
                name: "ix_lab_offline_sync_tenant_id_client_id",
                table: "lab_offline_sync",
                columns: new[] { "tenant_id", "client_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_offline_sync_tenant_id_status_received_at",
                table: "lab_offline_sync",
                columns: new[] { "tenant_id", "status", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_discount_tenant_id_order_id_is_active",
                table: "lab_order_discount",
                columns: new[] { "tenant_id", "order_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reserve_barcode_range_division_id",
                table: "lab_reserve_barcode_range",
                column: "division_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reserve_barcode_range_tenant_id_prefix_range_from",
                table: "lab_reserve_barcode_range",
                columns: new[] { "tenant_id", "prefix", "range_from" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_resource_rate_tenant_id_kind_code",
                table: "lab_resource_rate",
                columns: new[] { "tenant_id", "kind", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_route_deviation_tenant_id_resolved_at_detected_at",
                table: "lab_route_deviation",
                columns: new[] { "tenant_id", "resolved_at", "detected_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_route_deviation_tenant_id_sample_id_stage_code_kind",
                table: "lab_route_deviation",
                columns: new[] { "tenant_id", "sample_id", "stage_code", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_route_map_tenant_id_code",
                table: "lab_route_map",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_route_step_tenant_id_route_id_seq",
                table: "lab_route_step",
                columns: new[] { "tenant_id", "route_id", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_sample_disposal_act_tenant_id_number",
                table: "lab_sample_disposal_act",
                columns: new[] { "tenant_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_sample_retention_policy_tenant_id_section_id_biomaterial_type_id",
                table: "lab_sample_retention_policy",
                columns: new[] { "tenant_id", "section_id", "biomaterial_type_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_service_resource_tenant_id_test_code_kind",
                table: "lab_service_resource",
                columns: new[] { "tenant_id", "test_code", "kind" });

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

            migrationBuilder.CreateIndex(
                name: "ix_lab_work_rack_tenant_id_code",
                table: "lab_work_rack",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_work_rack_position_rack_id",
                table: "lab_work_rack_position",
                column: "rack_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_work_rack_position_sample_id",
                table: "lab_work_rack_position",
                column: "sample_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_work_rack_position_tenant_id_rack_id_position_released_at",
                table: "lab_work_rack_position",
                columns: new[] { "tenant_id", "rack_id", "position", "released_at" });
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
                name: "lab_collection_point_profile");

            migrationBuilder.DropTable(
                name: "lab_courier_scan");

            migrationBuilder.DropTable(
                name: "lab_db_backup");

            migrationBuilder.DropTable(
                name: "lab_discount");

            migrationBuilder.DropTable(
                name: "lab_downtime_incident");

            migrationBuilder.DropTable(
                name: "lab_ehealth_party_map");

            migrationBuilder.DropTable(
                name: "lab_fleet_check");

            migrationBuilder.DropTable(
                name: "lab_mail_attachment");

            migrationBuilder.DropTable(
                name: "lab_mail_reply");

            migrationBuilder.DropTable(
                name: "lab_migration_map");

            migrationBuilder.DropTable(
                name: "lab_migration_run");

            migrationBuilder.DropTable(
                name: "lab_monitoring_alert");

            migrationBuilder.DropTable(
                name: "lab_offline_sync");

            migrationBuilder.DropTable(
                name: "lab_order_discount");

            migrationBuilder.DropTable(
                name: "lab_reserve_barcode_range");

            migrationBuilder.DropTable(
                name: "lab_resource_rate");

            migrationBuilder.DropTable(
                name: "lab_route_deviation");

            migrationBuilder.DropTable(
                name: "lab_route_map");

            migrationBuilder.DropTable(
                name: "lab_route_step");

            migrationBuilder.DropTable(
                name: "lab_sample_disposal_act");

            migrationBuilder.DropTable(
                name: "lab_sample_retention_policy");

            migrationBuilder.DropTable(
                name: "lab_service_resource");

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

            migrationBuilder.DropTable(
                name: "lab_work_rack_position");

            migrationBuilder.DropTable(
                name: "lab_mail_card");

            migrationBuilder.DropTable(
                name: "lab_work_rack");

            migrationBuilder.DropColumn(
                name: "annual_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "credit_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "credit_limit_mode",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "visit_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "recipient_payer_id",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "collection_point_id",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "is_reserve_barcode",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "backdated_reason",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "is_backdated",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "limit_excess_amount",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "lab_courier_checkpoint");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "lab_courier_checkpoint");
        }
    }
}

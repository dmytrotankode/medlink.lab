using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0040_preanalytics_wave : Migration
    {
        private static readonly string[] TenantTables =
        {
            "lab_collection_point_profile", "lab_courier_scan", "lab_downtime_incident", "lab_offline_sync", "lab_reserve_barcode_range",
            "lab_sample_disposal_act", "lab_sample_retention_policy", "lab_work_rack", "lab_work_rack_position"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.AddColumn<bool>(
                name: "is_backdated",
                table: "lab_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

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
                name: "ix_lab_downtime_incident_tenant_id_started_at",
                table: "lab_downtime_incident",
                columns: new[] { "tenant_id", "started_at" });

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
                name: "ix_lab_reserve_barcode_range_division_id",
                table: "lab_reserve_barcode_range",
                column: "division_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reserve_barcode_range_tenant_id_prefix_range_from",
                table: "lab_reserve_barcode_range",
                columns: new[] { "tenant_id", "prefix", "range_from" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_sample_disposal_act_tenant_id_number",
                table: "lab_sample_disposal_act",
                columns: new[] { "tenant_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_sample_retention_policy_tenant_id_section_id_biomaterial_type_id",
                table: "lab_sample_retention_policy",
                columns: new[] { "tenant_id", "section_id", "biomaterial_type_id" });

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

            migrationBuilder.DropColumn(
                name: "recipient_payer_id",
                table: "lab_patient_notification");

            migrationBuilder.DropTable(
                name: "lab_collection_point_profile");

            migrationBuilder.DropTable(
                name: "lab_courier_scan");

            migrationBuilder.DropTable(
                name: "lab_downtime_incident");

            migrationBuilder.DropTable(
                name: "lab_offline_sync");

            migrationBuilder.DropTable(
                name: "lab_reserve_barcode_range");

            migrationBuilder.DropTable(
                name: "lab_sample_disposal_act");

            migrationBuilder.DropTable(
                name: "lab_sample_retention_policy");

            migrationBuilder.DropTable(
                name: "lab_work_rack_position");

            migrationBuilder.DropTable(
                name: "lab_work_rack");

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
                name: "is_backdated",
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

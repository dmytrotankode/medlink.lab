using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0010_preanalytics_logistics : Migration
    {
        private static readonly string[] NewTables = { "lab_courier_route", "lab_courier_route_point", "lab_courier_checkpoint", "lab_transport_container_type", "lab_transport_container", "lab_transport_container_item", "lab_transport_container_event" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "courier_max_transit_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 240);

            migrationBuilder.AddColumn<string>(
                name: "route_id",
                table: "lab_sample_logistics",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_barcode",
                table: "lab_order_sample",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "external_barcode_at",
                table: "lab_order_sample",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_barcode_by_id",
                table: "lab_order_sample",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_courier_checkpoint",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    manifest_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scanned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    scanned_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    temperature = table.Column<double>(type: "double precision", nullable: true),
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
                    table.PrimaryKey("pk_lab_courier_checkpoint", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_courier_checkpoint_department_id",
                        column: x => x.department_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_courier_checkpoint_manifest_id",
                        column: x => x.manifest_id,
                        principalTable: "lab_sample_logistics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_courier_route",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    courier_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    courier_phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    max_transit_minutes = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_lab_courier_route", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_transport_container_type",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    temp_min_c = table.Column<double>(type: "double precision", nullable: true),
                    temp_max_c = table.Column<double>(type: "double precision", nullable: true),
                    is_reusable = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_transport_container_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_courier_route_point",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    route_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    planned_offset_minutes = table.Column<int>(type: "integer", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_courier_route_point", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_courier_route_point_department_id",
                        column: x => x.department_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_courier_route_point_route_id",
                        column: x => x.route_id,
                        principalTable: "lab_courier_route",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_transport_container",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    type_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    origin_department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destination_department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    manifest_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    packed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    packed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sealed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    sealed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    temperature_seal = table.Column<double>(type: "double precision", nullable: true),
                    dispatched_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    dispatched_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    received_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    temperature_receipt = table.Column<double>(type: "double precision", nullable: true),
                    is_cold_chain_violated = table.Column<bool>(type: "boolean", nullable: false),
                    returned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    returned_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    extra_barcodes_json = table.Column<string>(type: "text", nullable: true),
                    missing_count = table.Column<int>(type: "integer", nullable: false),
                    extra_count = table.Column<int>(type: "integer", nullable: false),
                    damaged_count = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_transport_container", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_destination_department_id",
                        column: x => x.destination_department_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_manifest_id",
                        column: x => x.manifest_id,
                        principalTable: "lab_sample_logistics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_origin_department_id",
                        column: x => x.origin_department_id,
                        principalTable: "tn_division",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_type_id",
                        column: x => x.type_id,
                        principalTable: "lab_transport_container_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lab_transport_container_event",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    container_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    event_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    position = table.Column<int>(type: "integer", nullable: true),
                    temperature = table.Column<double>(type: "double precision", nullable: true),
                    details = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_transport_container_event", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_event_container_id",
                        column: x => x.container_id,
                        principalTable: "lab_transport_container",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_transport_container_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    container_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    packed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    packed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_transport_container_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_item_container_id",
                        column: x => x.container_id,
                        principalTable: "lab_transport_container",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_transport_container_item_sample_id",
                        column: x => x.sample_id,
                        principalTable: "lab_order_sample",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_sample_tenant_id_external_barcode",
                table: "lab_order_sample",
                columns: new[] { "tenant_id", "external_barcode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_checkpoint_department_id",
                table: "lab_courier_checkpoint",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_checkpoint_manifest_id",
                table: "lab_courier_checkpoint",
                column: "manifest_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_checkpoint_tenant_id_manifest_id_scanned_at",
                table: "lab_courier_checkpoint",
                columns: new[] { "tenant_id", "manifest_id", "scanned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_route_tenant_id_code",
                table: "lab_courier_route",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_route_point_department_id",
                table: "lab_courier_route_point",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_route_point_route_id",
                table: "lab_courier_route_point",
                column: "route_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_courier_route_point_tenant_id_route_id_seq",
                table: "lab_courier_route_point",
                columns: new[] { "tenant_id", "route_id", "seq" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_destination_department_id",
                table: "lab_transport_container",
                column: "destination_department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_manifest_id",
                table: "lab_transport_container",
                column: "manifest_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_origin_department_id",
                table: "lab_transport_container",
                column: "origin_department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_tenant_id_barcode",
                table: "lab_transport_container",
                columns: new[] { "tenant_id", "barcode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_tenant_id_status",
                table: "lab_transport_container",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_type_id",
                table: "lab_transport_container",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_event_container_id",
                table: "lab_transport_container_event",
                column: "container_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_event_tenant_id_container_id_at",
                table: "lab_transport_container_event",
                columns: new[] { "tenant_id", "container_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_item_container_id",
                table: "lab_transport_container_item",
                column: "container_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_item_sample_id",
                table: "lab_transport_container_item",
                column: "sample_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_item_tenant_id_container_id_position",
                table: "lab_transport_container_item",
                columns: new[] { "tenant_id", "container_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_item_tenant_id_container_id_sample_id",
                table: "lab_transport_container_item",
                columns: new[] { "tenant_id", "container_id", "sample_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_item_tenant_id_sample_id",
                table: "lab_transport_container_item",
                columns: new[] { "tenant_id", "sample_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_transport_container_type_tenant_id_code",
                table: "lab_transport_container_type",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            foreach (var table in NewTables)
            {
                MigrationHelpers.EnableRls(migrationBuilder, table);
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO lab_app;");
                migrationBuilder.Sql($"ALTER TABLE {table} OWNER TO lab_migrator;");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in NewTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_courier_checkpoint");

            migrationBuilder.DropTable(
                name: "lab_courier_route_point");

            migrationBuilder.DropTable(
                name: "lab_transport_container_event");

            migrationBuilder.DropTable(
                name: "lab_transport_container_item");

            migrationBuilder.DropTable(
                name: "lab_courier_route");

            migrationBuilder.DropTable(
                name: "lab_transport_container");

            migrationBuilder.DropTable(
                name: "lab_transport_container_type");

            migrationBuilder.DropIndex(
                name: "ix_lab_order_sample_tenant_id_external_barcode",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "courier_max_transit_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "route_id",
                table: "lab_sample_logistics");

            migrationBuilder.DropColumn(
                name: "external_barcode",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "external_barcode_at",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "external_barcode_by_id",
                table: "lab_order_sample");
        }
    }
}

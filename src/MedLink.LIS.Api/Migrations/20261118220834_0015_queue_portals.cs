using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0015_queue_portals : Migration
    {
        private static readonly string[] NewTables = { "lab_queue_service", "lab_queue_room", "lab_queue_ticket", "lab_partner_access" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_partner_access",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    subject_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    subject_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    issued_to = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key_hint = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_used_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    issued_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_partner_access", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_queue_room",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    service_codes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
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
                    table.PrimaryKey("pk_lab_queue_room", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_queue_service",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sla_minutes = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_lab_queue_service", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_queue_ticket",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    service_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    service_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    queue_day = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    appointment_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    check_in_code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    waiting_since = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    called_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    call_count = table.Column<int>(type: "integer", nullable: false),
                    room_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    room_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    serving_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    done_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    no_show_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    issued_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    called_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    access_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_queue_ticket", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_queue_ticket_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_partner_access_key_hash",
                table: "lab_partner_access",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_partner_access_tenant_id_kind_subject_id",
                table: "lab_partner_access",
                columns: new[] { "tenant_id", "kind", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_room_tenant_id_code",
                table: "lab_queue_room",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_service_tenant_id_code",
                table: "lab_queue_service",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_ticket_access_code",
                table: "lab_queue_ticket",
                column: "access_code");

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_ticket_patient_id",
                table: "lab_queue_ticket",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_ticket_tenant_id_patient_id",
                table: "lab_queue_ticket",
                columns: new[] { "tenant_id", "patient_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_ticket_tenant_id_queue_day_service_code_seq",
                table: "lab_queue_ticket",
                columns: new[] { "tenant_id", "queue_day", "service_code", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_queue_ticket_tenant_id_queue_day_status",
                table: "lab_queue_ticket",
                columns: new[] { "tenant_id", "queue_day", "status" });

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
                name: "lab_partner_access");

            migrationBuilder.DropTable(
                name: "lab_queue_room");

            migrationBuilder.DropTable(
                name: "lab_queue_service");

            migrationBuilder.DropTable(
                name: "lab_queue_ticket");
        }
    }
}

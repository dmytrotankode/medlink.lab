using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0047_post_notify_critical_cito : Migration
    {
        private static readonly string[] TenantTables = { "lab_cito_sla_rule", "lab_employee_messenger_link", "lab_notify_template", "lab_patient_messenger_link", "lab_portal_otp" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "sla_minutes",
                table: "lab_order",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ack_by_id",
                table: "lab_critical_alert",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ack_by_name",
                table: "lab_critical_alert",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ack_source",
                table: "lab_critical_alert",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "result_at",
                table: "lab_critical_alert",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_cito_sla_rule",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    department_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_cito_sla_rule", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_employee_messenger_link",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    linked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_employee_messenger_link", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_notify_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    attach_report = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_notify_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_patient_messenger_link",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    linked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_patient_messenger_link", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_patient_messenger_link_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_portal_otp",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    contact_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    consumed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_portal_otp", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_cito_sla_rule_tenant_id_kind_department_id_category",
                table: "lab_cito_sla_rule",
                columns: new[] { "tenant_id", "kind", "department_id", "category" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_employee_messenger_link_tenant_id_channel_external_id",
                table: "lab_employee_messenger_link",
                columns: new[] { "tenant_id", "channel", "external_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_employee_messenger_link_tenant_id_employee_id_channel",
                table: "lab_employee_messenger_link",
                columns: new[] { "tenant_id", "employee_id", "channel" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_notify_template_tenant_id_code_kind",
                table: "lab_notify_template",
                columns: new[] { "tenant_id", "code", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_messenger_link_patient_id",
                table: "lab_patient_messenger_link",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_messenger_link_tenant_id_channel_external_id",
                table: "lab_patient_messenger_link",
                columns: new[] { "tenant_id", "channel", "external_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_messenger_link_tenant_id_patient_id_channel",
                table: "lab_patient_messenger_link",
                columns: new[] { "tenant_id", "patient_id", "channel" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_portal_otp_tenant_id_contact_hash_created_on",
                table: "lab_portal_otp",
                columns: new[] { "tenant_id", "contact_hash", "created_on" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_cito_sla_rule");

            migrationBuilder.DropTable(
                name: "lab_employee_messenger_link");

            migrationBuilder.DropTable(
                name: "lab_notify_template");

            migrationBuilder.DropTable(
                name: "lab_patient_messenger_link");

            migrationBuilder.DropTable(
                name: "lab_portal_otp");

            migrationBuilder.DropColumn(
                name: "sla_minutes",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "ack_by_id",
                table: "lab_critical_alert");

            migrationBuilder.DropColumn(
                name: "ack_by_name",
                table: "lab_critical_alert");

            migrationBuilder.DropColumn(
                name: "ack_source",
                table: "lab_critical_alert");

            migrationBuilder.DropColumn(
                name: "result_at",
                table: "lab_critical_alert");
        }
    }
}

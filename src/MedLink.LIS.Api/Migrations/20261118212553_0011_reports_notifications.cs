using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0011_reports_notifications : Migration
    {
        private static readonly string[] NewTables = { "lab_report_template", "lab_report_archive", "lab_report_run", "lab_stat_daily", "lab_notify_channel" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_lab_patient_notification_tenant_id",
                table: "lab_patient_notification");

            migrationBuilder.AddColumn<bool>(
                name: "subscribed_to_notifications",
                table: "ord_patient",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "blood_group_journal_only_verified",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "blood_group_test_codes",
                table: "lab_settings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "BLOOD_ABO");

            migrationBuilder.AddColumn<string>(
                name: "rh_test_codes",
                table: "lab_settings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "RH_FACTOR");

            migrationBuilder.AddColumn<int>(
                name: "attempts",
                table: "lab_patient_notification",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "idempotency_key",
                table: "lab_patient_notification",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_error",
                table: "lab_patient_notification",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "locked_by",
                table: "lab_patient_notification",
                type: "character varying(96)",
                maxLength: 96,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "locked_until",
                table: "lab_patient_notification",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "message_text",
                table: "lab_patient_notification",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "next_attempt_at",
                table: "lab_patient_notification",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_message_id",
                table: "lab_patient_notification",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason_code",
                table: "lab_patient_notification",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_employee_id",
                table: "lab_patient_notification",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_masked",
                table: "lab_patient_notification",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_type",
                table: "lab_patient_notification",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "PATIENT");

            migrationBuilder.AddColumn<string>(
                name: "template_code",
                table: "lab_patient_notification",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "lab_patient_notification",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_notify_channel",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_notify_channel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_report_archive",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    variant = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    amends_version_no = table.Column<int>(type: "integer", nullable: true),
                    amend_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    html = table.Column<string>(type: "text", nullable: false),
                    pdf = table.Column<byte[]>(type: "bytea", nullable: true),
                    issued_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    duplicates_printed = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_report_archive", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_report_archive_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_report_run",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    report_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    params_json = table.Column<string>(type: "text", nullable: true),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    run_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    run_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    rows = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_report_run", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_report_run_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_report_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    variant = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    header_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    footer_text = table.Column<string>(type: "text", nullable: true),
                    languages = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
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
                    table.PrimaryKey("pk_lab_report_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stat_daily",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    day = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    package_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_cito = table.Column<bool>(type: "boolean", nullable: false),
                    tests = table.Column<int>(type: "integer", nullable: false),
                    reruns = table.Column<int>(type: "integer", nullable: false),
                    rejected = table.Column<int>(type: "integer", nullable: false),
                    tat_p50 = table.Column<double>(type: "double precision", nullable: true),
                    tat_p90 = table.Column<double>(type: "double precision", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_stat_daily", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_stat_daily_department_id",
                        column: x => x.department_id,
                        principalTable: "tn_division",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_notification_recipient_employee_id",
                table: "lab_patient_notification",
                column: "recipient_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_notification_tenant_id_idempotency_key",
                table: "lab_patient_notification",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_notification_tenant_id_status_next_attempt_at",
                table: "lab_patient_notification",
                columns: new[] { "tenant_id", "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_notify_channel_tenant_id_channel",
                table: "lab_notify_channel",
                columns: new[] { "tenant_id", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_archive_order_id",
                table: "lab_report_archive",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_archive_tenant_id_order_id_version_no",
                table: "lab_report_archive",
                columns: new[] { "tenant_id", "order_id", "version_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_run_patient_id",
                table: "lab_report_run",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_run_tenant_id_run_at",
                table: "lab_report_run",
                columns: new[] { "tenant_id", "run_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_template_tenant_id_variant_version",
                table: "lab_report_template",
                columns: new[] { "tenant_id", "variant", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_stat_daily_department_id",
                table: "lab_stat_daily",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_stat_daily_tenant_id_day",
                table: "lab_stat_daily",
                columns: new[] { "tenant_id", "day" });

            migrationBuilder.AddForeignKey(
                name: "fk_lab_patient_notification_recipient_employee_id",
                table: "lab_patient_notification",
                column: "recipient_employee_id",
                principalTable: "org_employee",
                principalColumn: "id");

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

            migrationBuilder.DropForeignKey(
                name: "fk_lab_patient_notification_recipient_employee_id",
                table: "lab_patient_notification");

            migrationBuilder.DropTable(
                name: "lab_notify_channel");

            migrationBuilder.DropTable(
                name: "lab_report_archive");

            migrationBuilder.DropTable(
                name: "lab_report_run");

            migrationBuilder.DropTable(
                name: "lab_report_template");

            migrationBuilder.DropTable(
                name: "lab_stat_daily");

            migrationBuilder.DropIndex(
                name: "ix_lab_patient_notification_recipient_employee_id",
                table: "lab_patient_notification");

            migrationBuilder.DropIndex(
                name: "ix_lab_patient_notification_tenant_id_idempotency_key",
                table: "lab_patient_notification");

            migrationBuilder.DropIndex(
                name: "ix_lab_patient_notification_tenant_id_status_next_attempt_at",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "subscribed_to_notifications",
                table: "ord_patient");

            migrationBuilder.DropColumn(
                name: "blood_group_journal_only_verified",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "blood_group_test_codes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "rh_test_codes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "attempts",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "idempotency_key",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "last_error",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "locked_by",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "locked_until",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "message_text",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "provider_message_id",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "reason_code",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "recipient_employee_id",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "recipient_masked",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "recipient_type",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "template_code",
                table: "lab_patient_notification");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "lab_patient_notification");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_notification_tenant_id",
                table: "lab_patient_notification",
                column: "tenant_id");
        }
    }
}

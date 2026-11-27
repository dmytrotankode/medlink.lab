using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Якість (пакет 3.1): журнал невідповідностей і CAPA, журнал доступу до результатів, конфіденційні й анонімні дослідження.</summary>
    public partial class _0036_quality : Migration
    {
        private static readonly string[] TenantTables = { "lab_nonconformity", "lab_nonconformity_action", "lab_result_access_log" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_confidential",
                table: "lab_test_profile",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "confidential_external_allowed",
                table: "lab_test_definition",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_confidential",
                table: "lab_test_definition",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "confidential_patient_notice",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<bool>(
                name: "nc_group_rejections_daily",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "nc_quality_manager_id",
                table: "lab_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nc_rejection_mode",
                table: "lab_settings",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "ALL");

            migrationBuilder.AddColumn<string>(
                name: "nc_rejection_reason_codes",
                table: "lab_settings",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "nc_reminder_days_before",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "allow_confidential_portal",
                table: "lab_payer",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "anonymous_code",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "anonymous_issued_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "anonymous_pin_failures",
                table: "lab_order",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "anonymous_pin_hash",
                table: "lab_order",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "anonymous_pin_locked_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_anonymous",
                table: "lab_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "lab_nonconformity",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    detected_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    detected_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_barcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    lockout_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source_ref = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    immediate_correction = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    root_cause = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    corrective_action = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    responsible_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    due_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    effectiveness_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    verified_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    verified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    process_step = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    result_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    related_ref = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    impact_on_issued = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    analysis_method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ishikawa_category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    recurrence_risk = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    action_required = table.Column<bool>(type: "boolean", nullable: true),
                    action_not_required_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    effectiveness_check_due = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    occurrence_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_nonconformity", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_nonconformity_action",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    no = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    responsible_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    due_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    done_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    done_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    evidence_file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    evidence_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    evidence_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    evidence_content = table.Column<byte[]>(type: "bytea", nullable: true),
                    reminded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_nonconformity_action", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_result_access_log",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    employee_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    test_codes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    is_confidential = table.Column<bool>(type: "boolean", nullable: false),
                    anonymous_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    comment = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_result_access_log", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_tenant_id_detected_at",
                table: "lab_nonconformity",
                columns: new[] { "tenant_id", "detected_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_tenant_id_number",
                table: "lab_nonconformity",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_tenant_id_source_source_ref",
                table: "lab_nonconformity",
                columns: new[] { "tenant_id", "source", "source_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_tenant_id_status_due_date",
                table: "lab_nonconformity",
                columns: new[] { "tenant_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_action_tenant_id_nonconformity_id_no",
                table: "lab_nonconformity_action",
                columns: new[] { "tenant_id", "nonconformity_id", "no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_nonconformity_action_tenant_id_responsible_id_status_due_date",
                table: "lab_nonconformity_action",
                columns: new[] { "tenant_id", "responsible_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_access_log_tenant_id_at",
                table: "lab_result_access_log",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_access_log_tenant_id_order_id_at",
                table: "lab_result_access_log",
                columns: new[] { "tenant_id", "order_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_access_log_tenant_id_patient_id_at",
                table: "lab_result_access_log",
                columns: new[] { "tenant_id", "patient_id", "at" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_nonconformity");

            migrationBuilder.DropTable(
                name: "lab_nonconformity_action");

            migrationBuilder.DropTable(
                name: "lab_result_access_log");

            migrationBuilder.DropColumn(
                name: "is_confidential",
                table: "lab_test_profile");

            migrationBuilder.DropColumn(
                name: "confidential_external_allowed",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "is_confidential",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "confidential_patient_notice",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "nc_group_rejections_daily",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "nc_quality_manager_id",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "nc_rejection_mode",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "nc_rejection_reason_codes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "nc_reminder_days_before",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "allow_confidential_portal",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "anonymous_code",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "anonymous_issued_at",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "anonymous_pin_failures",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "anonymous_pin_hash",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "anonymous_pin_locked_at",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "is_anonymous",
                table: "lab_order");
        }
    }
}

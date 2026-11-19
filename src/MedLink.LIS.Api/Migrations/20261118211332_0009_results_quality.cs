using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0009_results_quality : Migration
    {
        private static readonly string[] NewTables = { "lab_calibration", "lab_critical_alert", "lab_patient_consent", "lab_patient_merge", "lab_reagent_consumption", "lab_result_attempt", "lab_sop", "lab_staff_competency", "lab_sop_acknowledgement" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "calc_formula",
                table: "lab_test_result",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "calc_inputs_json",
                table: "lab_test_result",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "calibration_id",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "calibration_warning",
                table: "lab_test_result",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "dilution_factor",
                table: "lab_test_result",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_calculated",
                table: "lab_test_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "out_of_linearity",
                table: "lab_test_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "raw_value",
                table: "lab_test_result",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reagent_lot_id",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reagent_lot_number",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "block_on_expired_calibration",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "calibration_warn_days",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<string>(
                name: "competency_check_mode",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "OFF");

            migrationBuilder.AddColumn<string>(
                name: "critical_escalation_employee_id",
                table: "lab_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "critical_escalation_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<bool>(
                name: "critical_notify_enabled",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "reagent_write_off",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "units_per_test",
                table: "lab_reagent_lot",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<double>(
                name: "dilution_factor",
                table: "lab_order_test",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rerun_count",
                table: "lab_order_test",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "auto_dilution_factor",
                table: "lab_analyzer_parameter_map",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "linearity_high",
                table: "lab_analyzer_parameter_map",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "linearity_low",
                table: "lab_analyzer_parameter_map",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_calibration",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reagent_lot_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    calibrator_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    calibrator_lot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    performed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    calibration_value = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    accepted = table.Column<bool>(type: "boolean", nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    valid_until = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    next_due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    performed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_calibration", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_calibration_analyzer_id",
                        column: x => x.analyzer_id,
                        principalTable: "lab_analyzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_calibration_reagent_lot_id",
                        column: x => x.reagent_lot_id,
                        principalTable: "lab_reagent_lot",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_critical_alert",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    flag = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    detected_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    doctor_employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    doctor_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    doctor_notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    doctor_channels = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    escalate_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    escalated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    escalated_to_ids = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    acknowledged_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    panic_call_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_critical_alert", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_critical_alert_doctor_employee_id",
                        column: x => x.doctor_employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_critical_alert_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_patient_consent",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_granted = table.Column<bool>(type: "boolean", nullable: false),
                    granted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    recorded_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_patient_consent", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_patient_consent_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_patient_merge",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_caption = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    target_caption = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    different_ipn_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    moved_json = table.Column<string>(type: "text", nullable: false),
                    merged_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    merged_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_patient_merge", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_patient_merge_source_patient_id",
                        column: x => x.source_patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_patient_merge_target_patient_id",
                        column: x => x.target_patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_reagent_consumption",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    lot_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    result_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    units = table.Column<int>(type: "integer", nullable: false),
                    shortfall = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    warning = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_reagent_consumption", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_reagent_consumption_lot_id",
                        column: x => x.lot_id,
                        principalTable: "lab_reagent_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_result_attempt",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    attempt_no = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numeric_value = table.Column<double>(type: "double precision", nullable: true),
                    string_value = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    flag = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dilution_factor = table.Column<double>(type: "double precision", nullable: true),
                    raw_value = table.Column<double>(type: "double precision", nullable: true),
                    out_of_linearity = table.Column<bool>(type: "boolean", nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reagent_lot_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    entered_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    entered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    is_accepted = table.Column<bool>(type: "boolean", nullable: false),
                    superseded_by_rerun = table.Column<bool>(type: "boolean", nullable: false),
                    accepted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    accepted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_result_attempt", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_result_attempt_order_test_id",
                        column: x => x.order_test_id,
                        principalTable: "lab_order_test",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_sop",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    effective_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    review_due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    document_url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    target_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    target_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    approved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_sop", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_staff_competency",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    assessed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    valid_until = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    assessor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_staff_competency", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_staff_competency_employee_id",
                        column: x => x.employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_sop_acknowledgement",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sop_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sop_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sop_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    acknowledged_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_sop_acknowledgement", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_sop_acknowledgement_employee_id",
                        column: x => x.employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_sop_acknowledgement_sop_id",
                        column: x => x.sop_id,
                        principalTable: "lab_sop",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_settings_critical_escalation_employee_id",
                table: "lab_settings",
                column: "critical_escalation_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_calibration_analyzer_id",
                table: "lab_calibration",
                column: "analyzer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_calibration_reagent_lot_id",
                table: "lab_calibration",
                column: "reagent_lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_calibration_tenant_id_analyzer_id_test_code_performed_at",
                table: "lab_calibration",
                columns: new[] { "tenant_id", "analyzer_id", "test_code", "performed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_alert_doctor_employee_id",
                table: "lab_critical_alert",
                column: "doctor_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_alert_patient_id",
                table: "lab_critical_alert",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_alert_tenant_id_result_id",
                table: "lab_critical_alert",
                columns: new[] { "tenant_id", "result_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_alert_tenant_id_status_escalate_at",
                table: "lab_critical_alert",
                columns: new[] { "tenant_id", "status", "escalate_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_consent_patient_id",
                table: "lab_patient_consent",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_consent_tenant_id_patient_id_kind",
                table: "lab_patient_consent",
                columns: new[] { "tenant_id", "patient_id", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_merge_source_patient_id",
                table: "lab_patient_merge",
                column: "source_patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_merge_target_patient_id",
                table: "lab_patient_merge",
                column: "target_patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_merge_tenant_id_source_patient_id",
                table: "lab_patient_merge",
                columns: new[] { "tenant_id", "source_patient_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_merge_tenant_id_target_patient_id",
                table: "lab_patient_merge",
                columns: new[] { "tenant_id", "target_patient_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reagent_consumption_lot_id",
                table: "lab_reagent_consumption",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reagent_consumption_tenant_id",
                table: "lab_reagent_consumption",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attempt_order_test_id",
                table: "lab_result_attempt",
                column: "order_test_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attempt_tenant_id",
                table: "lab_result_attempt",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_sop_tenant_id_code_version",
                table: "lab_sop",
                columns: new[] { "tenant_id", "code", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_sop_acknowledgement_employee_id",
                table: "lab_sop_acknowledgement",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_sop_acknowledgement_sop_id",
                table: "lab_sop_acknowledgement",
                column: "sop_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_sop_acknowledgement_tenant_id_sop_id_employee_id",
                table: "lab_sop_acknowledgement",
                columns: new[] { "tenant_id", "sop_id", "employee_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_staff_competency_employee_id",
                table: "lab_staff_competency",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_staff_competency_tenant_id_employee_id_kind_target_code",
                table: "lab_staff_competency",
                columns: new[] { "tenant_id", "employee_id", "kind", "target_code" });

            migrationBuilder.AddForeignKey(
                name: "fk_lab_settings_critical_escalation_employee_id",
                table: "lab_settings",
                column: "critical_escalation_employee_id",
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
                name: "fk_lab_settings_critical_escalation_employee_id",
                table: "lab_settings");

            migrationBuilder.DropTable(
                name: "lab_calibration");

            migrationBuilder.DropTable(
                name: "lab_critical_alert");

            migrationBuilder.DropTable(
                name: "lab_patient_consent");

            migrationBuilder.DropTable(
                name: "lab_patient_merge");

            migrationBuilder.DropTable(
                name: "lab_reagent_consumption");

            migrationBuilder.DropTable(
                name: "lab_result_attempt");

            migrationBuilder.DropTable(
                name: "lab_sop_acknowledgement");

            migrationBuilder.DropTable(
                name: "lab_staff_competency");

            migrationBuilder.DropTable(
                name: "lab_sop");

            migrationBuilder.DropIndex(
                name: "ix_lab_settings_critical_escalation_employee_id",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "calc_formula",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "calc_inputs_json",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "calibration_id",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "calibration_warning",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "dilution_factor",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "is_calculated",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "out_of_linearity",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "raw_value",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "reagent_lot_id",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "reagent_lot_number",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "block_on_expired_calibration",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "calibration_warn_days",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "competency_check_mode",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_escalation_employee_id",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_escalation_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_notify_enabled",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "reagent_write_off",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "units_per_test",
                table: "lab_reagent_lot");

            migrationBuilder.DropColumn(
                name: "dilution_factor",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "rerun_count",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "auto_dilution_factor",
                table: "lab_analyzer_parameter_map");

            migrationBuilder.DropColumn(
                name: "linearity_high",
                table: "lab_analyzer_parameter_map");

            migrationBuilder.DropColumn(
                name: "linearity_low",
                table: "lab_analyzer_parameter_map");
        }
    }
}

using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0013_ehealth : Migration
    {
        private static readonly string[] NewTables = { "lab_ehealth_submission", "ehe_outbox", "lab_ehealth_specimen", "lab_ehealth_sign_session", "lab_conclusion_template", "lab_report_conclusion" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "conclusion_templates_enabled",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "ehealth_session_idle_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<int>(
                name: "ehealth_session_ttl_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<bool>(
                name: "ehealth_submit_inpatient",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "progressive_release",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "result_publish_on",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "RELEASED");

            migrationBuilder.AddColumn<string>(
                name: "ehealth_status",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "NOT_SENT");

            migrationBuilder.AddColumn<bool>(
                name: "publish_pending",
                table: "lab_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "published_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.Sql("""
                DO $$
                DECLARE tenants uuid[];
                DECLARE t uuid;
                BEGIN
                    PERFORM set_config('app.tenant_enumeration', 'on', true);
                    SELECT coalesce(array_agg(id), '{}') INTO tenants FROM tn_tenant;
                    PERFORM set_config('app.tenant_enumeration', '', true);
                    FOREACH t IN ARRAY tenants LOOP
                        PERFORM set_config('app.tenant_id', t::text, true);
                        UPDATE lab_order SET published_at = released_at WHERE tenant_id = t AND status = 'RELEASED' AND published_at IS NULL AND released_at IS NOT NULL;
                    END LOOP;
                    PERFORM set_config('app.tenant_id', '', true);
                END
                $$;
                """);

            migrationBuilder.AddColumn<string>(
                name: "ehealth_patient_id",
                table: "ehe_incoming_medical_referral",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ehealth_program_id",
                table: "ehe_incoming_medical_referral",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ehealth_status",
                table: "ehe_incoming_medical_referral",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "last_synced_at",
                table: "ehe_incoming_medical_referral",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "quantity_issued",
                table: "ehe_incoming_medical_referral",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "quantity_remaining",
                table: "ehe_incoming_medical_referral",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "used_in_ehealth",
                table: "ehe_incoming_medical_referral",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ehe_outbox",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    poll_attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    error_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    job_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    locked_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    locked_until = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    done_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehe_outbox", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_conclusion_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    service_catalog_service_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_conclusion_template", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_conclusion_template_service_catalog_service_id",
                        column: x => x.service_catalog_service_id,
                        principalTable: "ehe_service_catalog_service",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_ehealth_sign_session",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key_source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    signer = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_ids_json = table.Column<string>(type: "text", nullable: false),
                    provider_session_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    user_action_json = table.Column<string>(type: "text", nullable: true),
                    expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    result_json = table.Column<string>(type: "text", nullable: true),
                    error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_ehealth_sign_session", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_ehealth_specimen",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    package_json = table.Column<string>(type: "text", nullable: true),
                    package_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    signed_data = table.Column<string>(type: "text", nullable: true),
                    signed_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    signed_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    job_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    registered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_ehealth_specimen", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_ehealth_specimen_sample_id",
                        column: x => x.sample_id,
                        principalTable: "lab_order_sample",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_ehealth_submission",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    diagnostic_report_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    package_json = table.Column<string>(type: "text", nullable: true),
                    package_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    signed_data = table.Column<string>(type: "text", nullable: true),
                    signed_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    signed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    signed_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cert_serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    job_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ehealth_report_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_ehealth_submission", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_ehealth_submission_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_report_conclusion",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    template_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    indicator_codes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    performer_employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    interpreter_employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_report_conclusion", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_report_conclusion_interpreter_employee_id",
                        column: x => x.interpreter_employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_report_conclusion_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_report_conclusion_performer_employee_id",
                        column: x => x.performer_employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_ehe_outbox_tenant_id_idempotency_key",
                table: "ehe_outbox",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ehe_outbox_tenant_id_order_id",
                table: "ehe_outbox",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_ehe_outbox_tenant_id_status_next_attempt_at",
                table: "ehe_outbox",
                columns: new[] { "tenant_id", "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_conclusion_template_service_catalog_service_id",
                table: "lab_conclusion_template",
                column: "service_catalog_service_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_conclusion_template_tenant_id_code",
                table: "lab_conclusion_template",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_conclusion_template_tenant_id_service_catalog_service_id",
                table: "lab_conclusion_template",
                columns: new[] { "tenant_id", "service_catalog_service_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_sign_session_tenant_id_employee_id_state",
                table: "lab_ehealth_sign_session",
                columns: new[] { "tenant_id", "employee_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_specimen_sample_id",
                table: "lab_ehealth_specimen",
                column: "sample_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_specimen_tenant_id_ehealth_id",
                table: "lab_ehealth_specimen",
                columns: new[] { "tenant_id", "ehealth_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_specimen_tenant_id_sample_id",
                table: "lab_ehealth_specimen",
                columns: new[] { "tenant_id", "sample_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_submission_order_id",
                table: "lab_ehealth_submission",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_submission_tenant_id_order_id_status",
                table: "lab_ehealth_submission",
                columns: new[] { "tenant_id", "order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_interpreter_employee_id",
                table: "lab_report_conclusion",
                column: "interpreter_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_order_id",
                table: "lab_report_conclusion",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_performer_employee_id",
                table: "lab_report_conclusion",
                column: "performer_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_tenant_id_interpreter_employee_id",
                table: "lab_report_conclusion",
                columns: new[] { "tenant_id", "interpreter_employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_tenant_id_order_id",
                table: "lab_report_conclusion",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_report_conclusion_tenant_id_performer_employee_id",
                table: "lab_report_conclusion",
                columns: new[] { "tenant_id", "performer_employee_id" });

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
                name: "ehe_outbox");

            migrationBuilder.DropTable(
                name: "lab_conclusion_template");

            migrationBuilder.DropTable(
                name: "lab_ehealth_sign_session");

            migrationBuilder.DropTable(
                name: "lab_ehealth_specimen");

            migrationBuilder.DropTable(
                name: "lab_ehealth_submission");

            migrationBuilder.DropTable(
                name: "lab_report_conclusion");

            migrationBuilder.DropColumn(
                name: "conclusion_templates_enabled",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "ehealth_session_idle_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "ehealth_session_ttl_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "ehealth_submit_inpatient",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "progressive_release",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "result_publish_on",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "ehealth_status",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "publish_pending",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "published_at",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "ehealth_patient_id",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "ehealth_program_id",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "ehealth_status",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "last_synced_at",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "quantity_issued",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "quantity_remaining",
                table: "ehe_incoming_medical_referral");

            migrationBuilder.DropColumn(
                name: "used_in_ehealth",
                table: "ehe_incoming_medical_referral");
        }
    }
}

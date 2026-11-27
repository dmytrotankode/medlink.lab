using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0029_bench : Migration
    {
        private static readonly string[] TenantTables =
        [
            "lab_counting_template",
            "lab_critical_escalation_step",
            "lab_critical_value",
            "lab_differential_count",
            "lab_interpretation_template",
            "lab_result_dictionary_item",
            "lab_result_interpretation",
            "lab_user_preference",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "annul_reason",
                table: "lab_test_result",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "annulled_at",
                table: "lab_test_result",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "annulled_by_id",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "method_code",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "allow_free_text",
                table: "lab_test_definition",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "parent_test_code",
                table: "lab_test_definition",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "competency_check_point",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "VERIFY");

            migrationBuilder.AddColumn<string>(
                name: "report_unit_system",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "AS_ENTERED");

            migrationBuilder.AddColumn<string>(
                name: "tat_stage_norms_json",
                table: "lab_settings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "method_code",
                table: "lab_result_history",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "method_code",
                table: "lab_result_attempt",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "planned_method_code",
                table: "lab_order_test",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "escalation_level",
                table: "lab_critical_alert",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "method_code",
                table: "lab_analyzer_parameter_map",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_counting_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    applies_to = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    default_target = table.Column<int>(type: "integer", nullable: false),
                    allowed_targets = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    cells_json = table.Column<string>(type: "text", nullable: false),
                    morphology_json = table.Column<string>(type: "text", nullable: true),
                    wbc_test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_counting_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_critical_escalation_step",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    step_no = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    after_minutes = table.Column<int>(type: "integer", nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_critical_escalation_step", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_critical_value",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    crit_low = table.Column<double>(type: "double precision", nullable: true),
                    crit_high = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    source = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    approved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    review_due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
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
                    table.PrimaryKey("pk_lab_critical_value", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_differential_count",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    template_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<int>(type: "integer", nullable: false),
                    counts_json = table.Column<string>(type: "text", nullable: false),
                    wbc = table.Column<double>(type: "double precision", nullable: true),
                    morphology_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    counted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    counted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_differential_count", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_interpretation_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    flag_condition = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    value_from = table.Column<double>(type: "double precision", nullable: true),
                    value_to = table.Column<double>(type: "double precision", nullable: true),
                    second_test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    second_flag_condition = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    second_value_from = table.Column<double>(type: "double precision", nullable: true),
                    second_value_to = table.Column<double>(type: "double precision", nullable: true),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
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
                    table.PrimaryKey("pk_lab_interpretation_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_result_dictionary_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    short_code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    value = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    is_abnormal = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_result_dictionary_item", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_result_interpretation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    template_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    author_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    authored_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    changed_after_release = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_result_interpretation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_user_preference",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    pref_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    value_json = table.Column<string>(type: "text", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_user_preference", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_counting_template_tenant_id_code",
                table: "lab_counting_template",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_escalation_step_tenant_id_step_no",
                table: "lab_critical_escalation_step",
                columns: new[] { "tenant_id", "step_no" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_critical_value_tenant_id_test_code_is_active",
                table: "lab_critical_value",
                columns: new[] { "tenant_id", "test_code", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_differential_count_tenant_id_order_id_template_code",
                table: "lab_differential_count",
                columns: new[] { "tenant_id", "order_id", "template_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_interpretation_template_tenant_id_test_code_is_active",
                table: "lab_interpretation_template",
                columns: new[] { "tenant_id", "test_code", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_dictionary_item_tenant_id_test_code_short_code",
                table: "lab_result_dictionary_item",
                columns: new[] { "tenant_id", "test_code", "short_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_interpretation_tenant_id_order_id_order_test_id",
                table: "lab_result_interpretation",
                columns: new[] { "tenant_id", "order_id", "order_test_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_user_preference_tenant_id_employee_id_pref_key",
                table: "lab_user_preference",
                columns: new[] { "tenant_id", "employee_id", "pref_key" },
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
                name: "lab_counting_template");

            migrationBuilder.DropTable(
                name: "lab_critical_escalation_step");

            migrationBuilder.DropTable(
                name: "lab_critical_value");

            migrationBuilder.DropTable(
                name: "lab_differential_count");

            migrationBuilder.DropTable(
                name: "lab_interpretation_template");

            migrationBuilder.DropTable(
                name: "lab_result_dictionary_item");

            migrationBuilder.DropTable(
                name: "lab_result_interpretation");

            migrationBuilder.DropTable(
                name: "lab_user_preference");

            migrationBuilder.DropColumn(
                name: "annul_reason",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "annulled_at",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "annulled_by_id",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "method_code",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "allow_free_text",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "parent_test_code",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "competency_check_point",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "report_unit_system",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "tat_stage_norms_json",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "method_code",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "method_code",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "planned_method_code",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "escalation_level",
                table: "lab_critical_alert");

            migrationBuilder.DropColumn(
                name: "method_code",
                table: "lab_analyzer_parameter_map");
        }
    }
}

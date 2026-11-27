using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Обладнання й склад (пакет 3.3): паспорт, документи, журнал подій, регламенти ТО, простої, look-back, вкладення результатів;
    /// склад витратних матеріалів, інвентаризація, заявки, норми витрат; WHONET-зіставлення, експертні правила, локалізації інфекції,
    /// профілі мікробіологічних приладів; протоколи й серії ПЛР/ІФА; нові поля посіву, антибіотикограми й breakpoint-ів EUCAST.</summary>
    public partial class _0038_equipment_stock : Migration
    {
        private static readonly string[] TenantTables =
        {
            "lab_assay_protocol",
            "lab_cost_norm",
            "lab_equipment_document",
            "lab_equipment_downtime",
            "lab_equipment_event",
            "lab_equipment_lookback",
            "lab_equipment_maintenance_plan",
            "lab_equipment_passport",
            "lab_micro_code_map",
            "lab_micro_expert_rule",
            "lab_micro_infection_locus",
            "lab_micro_instrument_profile",
            "lab_plate_run",
            "lab_purchase_request",
            "lab_result_attachment",
            "lab_stock_inventory",
            "lab_stock_item",
            "lab_stock_level",
            "lab_stock_movement",
            "lab_plate_well",
            "lab_purchase_request_line",
            "lab_stock_inventory_line"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "applied_rule_code",
                table: "lab_susceptibility_result",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "hidden_on_report",
                table: "lab_susceptibility_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_atu",
                table: "lab_susceptibility_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "raw_interpretation",
                table: "lab_susceptibility_result",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rule_cancel_reason",
                table: "lab_susceptibility_result",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "rule_cancelled",
                table: "lab_susceptibility_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "rule_comment",
                table: "lab_susceptibility_result",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "atu_mic_values",
                table: "lab_eucast_breakpoint",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "atu_zone_high",
                table: "lab_eucast_breakpoint",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "atu_zone_low",
                table: "lab_eucast_breakpoint",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ecoff_mic",
                table: "lab_eucast_breakpoint",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ecoff_zone",
                table: "lab_eucast_breakpoint",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "admission_at",
                table: "lab_culture_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "hospital_acquired",
                table: "lab_culture_order",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "hospital_acquired_auto",
                table: "lab_culture_order",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "hospital_acquired_set_by_id",
                table: "lab_culture_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "infection_locus_code",
                table: "lab_culture_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "infection_type",
                table: "lab_culture_order",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "specimen_taken_at",
                table: "lab_culture_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_assay_protocol",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    targets_json = table.Column<string>(type: "text", nullable: true),
                    ic_target = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ic_ct_min = table.Column<double>(type: "double precision", nullable: true),
                    ic_ct_max = table.Column<double>(type: "double precision", nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    cutoff_formula = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    cutoff_k = table.Column<double>(type: "double precision", nullable: true),
                    grey_low = table.Column<double>(type: "double precision", nullable: true),
                    grey_high = table.Column<double>(type: "double precision", nullable: true),
                    nc_max_od = table.Column<double>(type: "double precision", nullable: true),
                    pc_min_od = table.Column<double>(type: "double precision", nullable: true),
                    blank_subtract = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_assay_protocol", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_cost_norm",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    qty_per_test = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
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
                    table.PrimaryKey("pk_lab_cost_norm", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_document",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    uploaded_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    uploaded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_equipment_document", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_downtime",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    started_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ended_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    return_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    return_justification = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    qc_check_json = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_equipment_downtime", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_event",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    performer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    performer_external = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    replaced_parts = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    affects_results = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    device_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    plan_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    checklist_json = table.Column<string>(type: "text", nullable: true),
                    calibration_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    downtime_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    signed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    signed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    correction_reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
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
                    table.PrimaryKey("pk_lab_equipment_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_lookback",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    event_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    measured_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reviewed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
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
                    table.PrimaryKey("pk_lab_equipment_lookback", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_maintenance_plan",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_type_id = table.Column<int>(type: "integer", nullable: true),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    period_days = table.Column<int>(type: "integer", nullable: false),
                    due_time = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    checklist_json = table.Column<string>(type: "text", nullable: false),
                    sop_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_equipment_maintenance_plan", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_equipment_passport",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    inventory_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    manufacturer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    model = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    manufacture_year = table.Column<int>(type: "integer", nullable: true),
                    supplier = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    service_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    service_contacts = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    commissioned_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    warranty_until = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    note = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    tech_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    tech_state_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tech_state_message = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    tech_state_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reagent_levels_json = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_equipment_passport", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_micro_code_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    lis_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    external_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    disk_content = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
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
                    table.PrimaryKey("pk_lab_micro_code_map", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_micro_expert_rule",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    eucast_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    organism_codes = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    organism_group = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    condition_antibiotic_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    condition_interpretation = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    condition_phenotype = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_antibiotic_codes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    target_category = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    infer_untested = table.Column<bool>(type: "boolean", nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_lab_micro_expert_rule", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_micro_infection_locus",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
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
                    table.PrimaryKey("pk_lab_micro_infection_locus", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_micro_instrument_profile",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    vendor = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    data_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    delimiter = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    columns_json = table.Column<string>(type: "text", nullable: false),
                    min_score = table.Column<double>(type: "double precision", nullable: true),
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
                    table.PrimaryKey("pk_lab_micro_instrument_profile", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_plate_run",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    protocol_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_valid = table.Column<bool>(type: "boolean", nullable: false),
                    invalid_reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    cutoff = table.Column<double>(type: "double precision", nullable: true),
                    imported_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    imported_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    applied_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_plate_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_purchase_request",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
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
                    table.PrimaryKey("pk_lab_purchase_request", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_result_attachment",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    channel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    content_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    data = table.Column<byte[]>(type: "bytea", nullable: true),
                    series_json = table.Column<string>(type: "text", nullable: true),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    show_on_report = table.Column<bool>(type: "boolean", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_result_attachment", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stock_inventory",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    posted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                    table.PrimaryKey("pk_lab_stock_inventory", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stock_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    pack_size = table.Column<int>(type: "integer", nullable: false),
                    supplier = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    catalog_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pack_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reagent_item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tube_type_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_lab_stock_item", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stock_level",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    min_qty = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    max_qty = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_stock_level", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stock_movement",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    lot_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    expiry_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    unit_value = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    document_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    related_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    actor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_stock_movement", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_plate_well",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    run_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    well = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    role = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    barcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    target = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    ic_value = table.Column<double>(type: "double precision", nullable: true),
                    index_value = table.Column<double>(type: "double precision", nullable: true),
                    quantity = table.Column<double>(type: "double precision", nullable: true),
                    interpretation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    retest_required = table.Column<bool>(type: "boolean", nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    applied_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_plate_well", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_plate_well_run_id",
                        column: x => x.run_id,
                        principalTable: "lab_plate_run",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_purchase_request_line",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    packages = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_purchase_request_line", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_purchase_request_line_request_id",
                        column: x => x.request_id,
                        principalTable: "lab_purchase_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_stock_inventory_line",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    inventory_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expected_qty = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    counted_qty = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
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
                    table.PrimaryKey("pk_lab_stock_inventory_line", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_stock_inventory_line_inventory_id",
                        column: x => x.inventory_id,
                        principalTable: "lab_stock_inventory",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_assay_protocol_tenant_id_code",
                table: "lab_assay_protocol",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_cost_norm_tenant_id_test_code_item_id",
                table: "lab_cost_norm",
                columns: new[] { "tenant_id", "test_code", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_document_tenant_id_analyzer_id",
                table: "lab_equipment_document",
                columns: new[] { "tenant_id", "analyzer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_downtime_tenant_id_analyzer_id_ended_at",
                table: "lab_equipment_downtime",
                columns: new[] { "tenant_id", "analyzer_id", "ended_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_event_tenant_id_analyzer_id_started_at",
                table: "lab_equipment_event",
                columns: new[] { "tenant_id", "analyzer_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_event_tenant_id_plan_id_analyzer_id",
                table: "lab_equipment_event",
                columns: new[] { "tenant_id", "plan_id", "analyzer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_lookback_tenant_id_event_id_order_test_id",
                table: "lab_equipment_lookback",
                columns: new[] { "tenant_id", "event_id", "order_test_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_maintenance_plan_tenant_id",
                table: "lab_equipment_maintenance_plan",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_equipment_passport_tenant_id_analyzer_id",
                table: "lab_equipment_passport",
                columns: new[] { "tenant_id", "analyzer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_micro_code_map_tenant_id_scope_kind_external_code",
                table: "lab_micro_code_map",
                columns: new[] { "tenant_id", "scope", "kind", "external_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_micro_code_map_tenant_id_scope_kind_lis_code",
                table: "lab_micro_code_map",
                columns: new[] { "tenant_id", "scope", "kind", "lis_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_micro_expert_rule_tenant_id_code",
                table: "lab_micro_expert_rule",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_micro_infection_locus_tenant_id_code",
                table: "lab_micro_infection_locus",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_micro_instrument_profile_tenant_id_code",
                table: "lab_micro_instrument_profile",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_plate_run_tenant_id_number",
                table: "lab_plate_run",
                columns: new[] { "tenant_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_plate_well_run_id",
                table: "lab_plate_well",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_plate_well_tenant_id_run_id_well",
                table: "lab_plate_well",
                columns: new[] { "tenant_id", "run_id", "well" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_purchase_request_tenant_id_number",
                table: "lab_purchase_request",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_purchase_request_line_request_id",
                table: "lab_purchase_request_line",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_purchase_request_line_tenant_id",
                table: "lab_purchase_request_line",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attachment_tenant_id_order_id_sample_id",
                table: "lab_result_attachment",
                columns: new[] { "tenant_id", "order_id", "sample_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attachment_tenant_id_order_test_id",
                table: "lab_result_attachment",
                columns: new[] { "tenant_id", "order_test_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_inventory_tenant_id_number",
                table: "lab_stock_inventory",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_inventory_line_inventory_id",
                table: "lab_stock_inventory_line",
                column: "inventory_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_inventory_line_tenant_id",
                table: "lab_stock_inventory_line",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_item_tenant_id_code",
                table: "lab_stock_item",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_level_tenant_id_item_id_division_id",
                table: "lab_stock_level",
                columns: new[] { "tenant_id", "item_id", "division_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_movement_tenant_id_item_id_division_id",
                table: "lab_stock_movement",
                columns: new[] { "tenant_id", "item_id", "division_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_stock_movement_tenant_id_kind_related_id",
                table: "lab_stock_movement",
                columns: new[] { "tenant_id", "kind", "related_id" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_assay_protocol");

            migrationBuilder.DropTable(
                name: "lab_cost_norm");

            migrationBuilder.DropTable(
                name: "lab_equipment_document");

            migrationBuilder.DropTable(
                name: "lab_equipment_downtime");

            migrationBuilder.DropTable(
                name: "lab_equipment_event");

            migrationBuilder.DropTable(
                name: "lab_equipment_lookback");

            migrationBuilder.DropTable(
                name: "lab_equipment_maintenance_plan");

            migrationBuilder.DropTable(
                name: "lab_equipment_passport");

            migrationBuilder.DropTable(
                name: "lab_micro_code_map");

            migrationBuilder.DropTable(
                name: "lab_micro_expert_rule");

            migrationBuilder.DropTable(
                name: "lab_micro_infection_locus");

            migrationBuilder.DropTable(
                name: "lab_micro_instrument_profile");

            migrationBuilder.DropTable(
                name: "lab_plate_well");

            migrationBuilder.DropTable(
                name: "lab_purchase_request_line");

            migrationBuilder.DropTable(
                name: "lab_result_attachment");

            migrationBuilder.DropTable(
                name: "lab_stock_inventory_line");

            migrationBuilder.DropTable(
                name: "lab_stock_item");

            migrationBuilder.DropTable(
                name: "lab_stock_level");

            migrationBuilder.DropTable(
                name: "lab_stock_movement");

            migrationBuilder.DropTable(
                name: "lab_plate_run");

            migrationBuilder.DropTable(
                name: "lab_purchase_request");

            migrationBuilder.DropTable(
                name: "lab_stock_inventory");

            migrationBuilder.DropColumn(
                name: "applied_rule_code",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "hidden_on_report",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "is_atu",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "raw_interpretation",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "rule_cancel_reason",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "rule_cancelled",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "rule_comment",
                table: "lab_susceptibility_result");

            migrationBuilder.DropColumn(
                name: "atu_mic_values",
                table: "lab_eucast_breakpoint");

            migrationBuilder.DropColumn(
                name: "atu_zone_high",
                table: "lab_eucast_breakpoint");

            migrationBuilder.DropColumn(
                name: "atu_zone_low",
                table: "lab_eucast_breakpoint");

            migrationBuilder.DropColumn(
                name: "ecoff_mic",
                table: "lab_eucast_breakpoint");

            migrationBuilder.DropColumn(
                name: "ecoff_zone",
                table: "lab_eucast_breakpoint");

            migrationBuilder.DropColumn(
                name: "admission_at",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "hospital_acquired",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "hospital_acquired_auto",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "hospital_acquired_set_by_id",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "infection_locus_code",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "infection_type",
                table: "lab_culture_order");

            migrationBuilder.DropColumn(
                name: "specimen_taken_at",
                table: "lab_culture_order");
        }
    }
}

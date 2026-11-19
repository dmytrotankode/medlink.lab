using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0016_pathology : Migration
    {
        private static readonly string[] NewTables =
        {
            "lab_path_referral", "lab_path_object", "lab_path_block", "lab_path_slide", "lab_path_stage_log", "lab_path_report",
            "lab_path_ihc_result", "lab_path_cito_notice", "lab_path_issue", "lab_path_dispatch", "lab_path_sendout", "lab_path_device",
            "lab_path_storage_room", "lab_path_template", "dct_icdo", "lab_stain_method", "lab_ihc_reflex_rule", "lab_path_material_type",
            "lab_fixative", "lab_path_reject_reason", "lab_path_cyto_item", "lab_path_price"
        };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "path_double_sign_types",
                table: "lab_settings",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pathology_cito_target_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "pathology_fixation_max_hours",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 72);

            migrationBuilder.AddColumn<int>(
                name: "pathology_fixation_min_hours",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.AddColumn<bool>(
                name: "pathology_mirror_to_simplex_cabinet",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "case_no",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lab_department",
                table: "lab_order",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mis_operation_id",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pathology_kind",
                table: "lab_order",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "sla_due_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "dct_icdo",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    axis = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    version = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dct_icdo", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_fixative",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    min_hours = table.Column<int>(type: "integer", nullable: false),
                    max_hours = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_lab_fixative", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_ihc_reflex_rule",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    topo_from = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    topo_to = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    morph_codes = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    panel = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    why = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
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
                    table.PrimaryKey("pk_lab_ihc_reflex_rule", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_cito_notice",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    notified_person = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    read_back = table.Column<bool>(type: "boolean", nullable: false),
                    minutes_from_receipt = table.Column<int>(type: "integer", nullable: false),
                    notified_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_cito_notice", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_cyto_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    is_high = table.Column<bool>(type: "boolean", nullable: false),
                    is_normal = table.Column<bool>(type: "boolean", nullable: false),
                    materials = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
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
                    table.PrimaryKey("pk_lab_path_cyto_item", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_device",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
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
                    table.PrimaryKey("pk_lab_path_device", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_dispatch",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    report_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    requested_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_dispatch", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_issue",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    block_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    recipient = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    document = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    purpose = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    due_back = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    returned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    issued_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    recipient_unit = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_issue", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_material_type",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    sla_days = table.Column<int>(type: "integer", nullable: false),
                    service_group = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    base_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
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
                    table.PrimaryKey("pk_lab_path_material_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_object",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    letter = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    mark = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    localization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    fragments = table.Column<int>(type: "integer", nullable: false),
                    fixative = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    taken_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    fixation_start_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_labeled = table.Column<bool>(type: "boolean", nullable: false),
                    is_external = table.Column<bool>(type: "boolean", nullable: false),
                    accepted = table.Column<bool>(type: "boolean", nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    remainder_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    remainder_note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_object", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_price",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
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
                    table.PrimaryKey("pk_lab_path_price", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_referral",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    form014_json = table.Column<string>(type: "text", nullable: true),
                    biopsy_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    primary_case_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    clinical_data = table.Column<string>(type: "text", nullable: true),
                    clinical_dx_icd10 = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    referring_doctor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    referring_department = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    medical_card_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    operation_text = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    marking_text = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    external_institution = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    external_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    external_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    external_slides = table.Column<int>(type: "integer", nullable: false),
                    external_blocks = table.Column<int>(type: "integer", nullable: false),
                    template_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    intake_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    accepted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    accepted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reject_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    reject_comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    macro = table.Column<string>(type: "text", nullable: true),
                    gross_finished_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    gross_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pathologist_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pathologist_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    assistant_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    assistant_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    cito_notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cycle_day = table.Column<int>(type: "integer", nullable: true),
                    last_menstrual_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    menopause_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    result_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    cyto_material = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    prepared_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    screen_assessment = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    screen_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    screener_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    screener_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    screened_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    double_sign_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    cito_discrepancy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    cito_discrepancy_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_referral", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_path_referral_assistant_id",
                        column: x => x.assistant_id,
                        principalTable: "org_employee",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_path_referral_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_path_referral_pathologist_id",
                        column: x => x.pathologist_id,
                        principalTable: "org_employee",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_path_reject_reason",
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
                    table.PrimaryKey("pk_lab_path_reject_reason", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_report",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    addendum_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    macro = table.Column<string>(type: "text", nullable: true),
                    micro = table.Column<string>(type: "text", nullable: true),
                    conclusion_text = table.Column<string>(type: "text", nullable: true),
                    icd10 = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    icdo_topo = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    icdo_morph = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    grade = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    pt = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    pn = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ln_total = table.Column<int>(type: "integer", nullable: true),
                    ln_positive = table.Column<int>(type: "integer", nullable: true),
                    margin = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    lvi = table.Column<bool>(type: "boolean", nullable: true),
                    pni = table.Column<bool>(type: "boolean", nullable: true),
                    changes_diagnosis = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    adequacy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    cyto_category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    recommendation = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    consultant_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_preliminary_sent = table.Column<bool>(type: "boolean", nullable: false),
                    signed_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    signed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    signed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    signature_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    first_signed_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    first_signed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    first_signed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    first_signature_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_report", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_sendout",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    block_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    performer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    purpose = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    sent_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    external_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    returned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    result_text = table.Column<string>(type: "text", nullable: true),
                    addendum_version = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_lab_path_sendout", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_path_sendout_performer_id",
                        column: x => x.performer_id,
                        principalTable: "lab_performer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_stage_log",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    block_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    slide_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    performed_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    performed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    performed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    device = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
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
                    table.PrimaryKey("pk_lab_path_stage_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_storage_room",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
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
                    table.PrimaryKey("pk_lab_path_storage_room", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_template",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    macro = table.Column<string>(type: "text", nullable: true),
                    micro = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("pk_lab_path_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_stain_method",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    is_ihc = table.Column<bool>(type: "boolean", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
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
                    table.PrimaryKey("pk_lab_stain_method", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_ihc_result",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    report_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    slide_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    marker = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    result_text = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    score = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_ihc_result", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_path_ihc_result_report_id",
                        column: x => x.report_id,
                        principalTable: "lab_path_report",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_block",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    object_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    pieces = table.Column<int>(type: "integer", nullable: false),
                    is_external = table.Column<bool>(type: "boolean", nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    storage_location = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    room_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    track = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_block", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_path_block_object_id",
                        column: x => x.object_id,
                        principalTable: "lab_path_object",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_path_block_room_id",
                        column: x => x.room_id,
                        principalTable: "lab_path_storage_room",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_path_slide",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    block_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    stain_method = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    is_ihc = table.Column<bool>(type: "boolean", nullable: false),
                    marker = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    antibody_lot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_external = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    wsi_url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    wsi_format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    wsi_scanner = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    wsi_magnification = table.Column<int>(type: "integer", nullable: true),
                    wsi_scanned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    wsi_attached_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    wsi_attached_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    wsi_note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    control_result = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    control_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ordered_from = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    covered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    disposed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    dispose_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    replaces_slide_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_slide", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_path_slide_block_id",
                        column: x => x.block_id,
                        principalTable: "lab_path_block",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_tenant_id_lab_department",
                table: "lab_order",
                columns: new[] { "tenant_id", "lab_department" });

            migrationBuilder.CreateIndex(
                name: "ix_dct_icdo_tenant_id_axis_code",
                table: "dct_icdo",
                columns: new[] { "tenant_id", "axis", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_fixative_tenant_id",
                table: "lab_fixative",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_ihc_reflex_rule_tenant_id",
                table: "lab_ihc_reflex_rule",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_object_id",
                table: "lab_path_block",
                column: "object_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_room_id",
                table: "lab_path_block",
                column: "room_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_tenant_id_barcode",
                table: "lab_path_block",
                columns: new[] { "tenant_id", "barcode" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_tenant_id_object_id",
                table: "lab_path_block",
                columns: new[] { "tenant_id", "object_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_tenant_id_order_id",
                table: "lab_path_block",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_block_tenant_id_room_id",
                table: "lab_path_block",
                columns: new[] { "tenant_id", "room_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_cito_notice_tenant_id_order_id",
                table: "lab_path_cito_notice",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_cyto_item_tenant_id_kind_code",
                table: "lab_path_cyto_item",
                columns: new[] { "tenant_id", "kind", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_device_tenant_id_code",
                table: "lab_path_device",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_dispatch_tenant_id",
                table: "lab_path_dispatch",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_ihc_result_report_id",
                table: "lab_path_ihc_result",
                column: "report_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_ihc_result_tenant_id_report_id",
                table: "lab_path_ihc_result",
                columns: new[] { "tenant_id", "report_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_issue_tenant_id_block_id_returned_at",
                table: "lab_path_issue",
                columns: new[] { "tenant_id", "block_id", "returned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_material_type_tenant_id_code",
                table: "lab_path_material_type",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_object_tenant_id_barcode",
                table: "lab_path_object",
                columns: new[] { "tenant_id", "barcode" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_object_tenant_id_order_id",
                table: "lab_path_object",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_price_tenant_id_code",
                table: "lab_path_price",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_assistant_id",
                table: "lab_path_referral",
                column: "assistant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_order_id",
                table: "lab_path_referral",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_pathologist_id",
                table: "lab_path_referral",
                column: "pathologist_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_tenant_id_assistant_id",
                table: "lab_path_referral",
                columns: new[] { "tenant_id", "assistant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_tenant_id_intake_status",
                table: "lab_path_referral",
                columns: new[] { "tenant_id", "intake_status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_tenant_id_order_id",
                table: "lab_path_referral",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_referral_tenant_id_pathologist_id",
                table: "lab_path_referral",
                columns: new[] { "tenant_id", "pathologist_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_reject_reason_tenant_id",
                table: "lab_path_reject_reason",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_report_tenant_id_order_id_version",
                table: "lab_path_report",
                columns: new[] { "tenant_id", "order_id", "version" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_sendout_performer_id",
                table: "lab_path_sendout",
                column: "performer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_sendout_tenant_id_block_id_status",
                table: "lab_path_sendout",
                columns: new[] { "tenant_id", "block_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_sendout_tenant_id_order_id",
                table: "lab_path_sendout",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_sendout_tenant_id_performer_id",
                table: "lab_path_sendout",
                columns: new[] { "tenant_id", "performer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_block_id",
                table: "lab_path_slide",
                column: "block_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_tenant_id_barcode",
                table: "lab_path_slide",
                columns: new[] { "tenant_id", "barcode" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_tenant_id_block_id",
                table: "lab_path_slide",
                columns: new[] { "tenant_id", "block_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_tenant_id_order_id",
                table: "lab_path_slide",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_stage_log_tenant_id_order_id_performed_at",
                table: "lab_path_stage_log",
                columns: new[] { "tenant_id", "order_id", "performed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_storage_room_tenant_id",
                table: "lab_path_storage_room",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_template_tenant_id",
                table: "lab_path_template",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_stain_method_tenant_id_code",
                table: "lab_stain_method",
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
                name: "dct_icdo");

            migrationBuilder.DropTable(
                name: "lab_fixative");

            migrationBuilder.DropTable(
                name: "lab_ihc_reflex_rule");

            migrationBuilder.DropTable(
                name: "lab_path_cito_notice");

            migrationBuilder.DropTable(
                name: "lab_path_cyto_item");

            migrationBuilder.DropTable(
                name: "lab_path_device");

            migrationBuilder.DropTable(
                name: "lab_path_dispatch");

            migrationBuilder.DropTable(
                name: "lab_path_ihc_result");

            migrationBuilder.DropTable(
                name: "lab_path_issue");

            migrationBuilder.DropTable(
                name: "lab_path_material_type");

            migrationBuilder.DropTable(
                name: "lab_path_price");

            migrationBuilder.DropTable(
                name: "lab_path_referral");

            migrationBuilder.DropTable(
                name: "lab_path_reject_reason");

            migrationBuilder.DropTable(
                name: "lab_path_sendout");

            migrationBuilder.DropTable(
                name: "lab_path_slide");

            migrationBuilder.DropTable(
                name: "lab_path_stage_log");

            migrationBuilder.DropTable(
                name: "lab_path_template");

            migrationBuilder.DropTable(
                name: "lab_stain_method");

            migrationBuilder.DropTable(
                name: "lab_path_report");

            migrationBuilder.DropTable(
                name: "lab_path_block");

            migrationBuilder.DropTable(
                name: "lab_path_object");

            migrationBuilder.DropTable(
                name: "lab_path_storage_room");

            migrationBuilder.DropIndex(
                name: "ix_lab_order_tenant_id_lab_department",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "path_double_sign_types",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "pathology_cito_target_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "pathology_fixation_max_hours",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "pathology_fixation_min_hours",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "pathology_mirror_to_simplex_cabinet",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "case_no",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "lab_department",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "mis_operation_id",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "pathology_kind",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "sla_due_at",
                table: "lab_order");
        }
    }
}

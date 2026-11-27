using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>ВКЯ розширений (пакет 3.2): правила Вестгарда матеріалу, TEa, невизначеність, мітки подій, підписи документів якості,
    /// ЗОЯ (програми, раунди, зразки, результати, альтернативна оцінка), зіставність приладів, верифікація методик, реєстр ризиків.</summary>
    public partial class _0037_qc_extended : Migration
    {
        private static readonly string[] TenantTables =
        {
            "lab_comparability_study",
            "lab_comparability_value",
            "lab_eqa_alternative",
            "lab_eqa_program",
            "lab_method_validation",
            "lab_qc_calibrator_uncertainty",
            "lab_qc_event",
            "lab_qc_risk",
            "lab_qc_signature",
            "lab_qc_tea",
            "lab_eqa_analyte",
            "lab_eqa_round",
            "lab_eqa_sample",
            "lab_eqa_result"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_provisional",
                table: "lab_qc_target",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "active_rules_json",
                table: "lab_qc_material",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "previous_material_id",
                table: "lab_qc_material",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "violations_json",
                table: "lab_analyzer_lockout",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateTable(
                name: "lab_comparability_study",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reference_analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_ids_json = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    period_months = table.Column<int>(type: "integer", nullable: false),
                    planned_samples = table.Column<int>(type: "integer", nullable: false),
                    concentration_range = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    criterion_pct = table.Column<double>(type: "double precision", nullable: true),
                    planned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    performed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    conclusion_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_comparability_study", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_comparability_value",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    study_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_label = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: false),
                    value_source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    result_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_comparability_value", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_alternative",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    assessment_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    plan_frequency = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    partner = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    performed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    criterion_pct = table.Column<double>(type: "double precision", nullable: true),
                    criterion = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    samples_json = table.Column<string>(type: "text", nullable: false),
                    conclusion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_eqa_alternative", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_program",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    provider = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    participant_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    contract_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    period_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    period_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    rounds_per_year = table.Column<int>(type: "integer", nullable: false),
                    contact_person = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    certificate_file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    certificate_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    certificate_content = table.Column<byte[]>(type: "bytea", nullable: true),
                    capa_on_repeated_questionable = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_eqa_program", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_method_validation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    subject = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reagent_lot_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    method_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    parameters_json = table.Column<string>(type: "text", nullable: false),
                    comparability_study_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    conclusion = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_method_validation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_qc_calibrator_uncertainty",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    calibrator_lot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    calibrator_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    expanded_uncertainty_pct = table.Column<double>(type: "double precision", nullable: false),
                    coverage_k = table.Column<double>(type: "double precision", nullable: false),
                    certificate_ref = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    valid_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_qc_calibrator_uncertainty", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_qc_event",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    event_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    description = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    performed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    performed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_ref = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_qc_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_qc_risk",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    risk = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    probability = table.Column<int>(type: "integer", nullable: false),
                    severity = table.Column<int>(type: "integer", nullable: false),
                    consequences = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    measures = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    owner_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    review_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_qc_risk", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_qc_signature",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    document_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    document_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    meaning = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    full_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    position = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    lab_role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    signed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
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
                    table.PrimaryKey("pk_lab_qc_signature", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_qc_tea",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tea_pct = table.Column<double>(type: "double precision", nullable: false),
                    tea_abs = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    valid_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    valid_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    approved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    approved_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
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
                    table.PrimaryKey("pk_lab_qc_tea", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_analyte",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    program_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    provider_analyte_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    method = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    provider_unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    conversion_factor = table.Column<double>(type: "double precision", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_eqa_analyte", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_eqa_analyte_program_id",
                        column: x => x.program_id,
                        principalTable: "lab_eqa_program",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_round",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    program_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    round_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    due_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    submitted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    submitted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    no_action_justification = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("pk_lab_eqa_round", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_eqa_round_program_id",
                        column: x => x.program_id,
                        principalTable: "lab_eqa_program",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_sample",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    round_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_eqa_sample", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_eqa_sample_round_id",
                        column: x => x.round_id,
                        principalTable: "lab_eqa_round",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_eqa_result",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    round_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sample_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyte_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    measured_value = table.Column<double>(type: "double precision", nullable: true),
                    value_source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    measured_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    assigned_value = table.Column<double>(type: "double precision", nullable: true),
                    sigma_pt = table.Column<double>(type: "double precision", nullable: true),
                    lower_limit = table.Column<double>(type: "double precision", nullable: true),
                    upper_limit = table.Column<double>(type: "double precision", nullable: true),
                    peer_mean = table.Column<double>(type: "double precision", nullable: true),
                    peer_sd = table.Column<double>(type: "double precision", nullable: true),
                    participants = table.Column<int>(type: "integer", nullable: true),
                    provider_evaluation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    z_score = table.Column<double>(type: "double precision", nullable: true),
                    sdi = table.Column<double>(type: "double precision", nullable: true),
                    deviation_pct = table.Column<double>(type: "double precision", nullable: true),
                    tea_pct = table.Column<double>(type: "double precision", nullable: true),
                    within_tea = table.Column<bool>(type: "boolean", nullable: true),
                    evaluation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    evaluation_basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    evaluated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    nonconformity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_eqa_result", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_eqa_result_analyte_id",
                        column: x => x.analyte_id,
                        principalTable: "lab_eqa_analyte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_eqa_result_sample_id",
                        column: x => x.sample_id,
                        principalTable: "lab_eqa_sample",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_comparability_study_tenant_id_test_code_planned_at",
                table: "lab_comparability_study",
                columns: new[] { "tenant_id", "test_code", "planned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_comparability_value_tenant_id_study_id_sample_label_analyzer_id",
                table: "lab_comparability_value",
                columns: new[] { "tenant_id", "study_id", "sample_label", "analyzer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_alternative_tenant_id_test_code_performed_at",
                table: "lab_eqa_alternative",
                columns: new[] { "tenant_id", "test_code", "performed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_analyte_program_id",
                table: "lab_eqa_analyte",
                column: "program_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_analyte_tenant_id_program_id_test_code_analyzer_id",
                table: "lab_eqa_analyte",
                columns: new[] { "tenant_id", "program_id", "test_code", "analyzer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_program_tenant_id",
                table: "lab_eqa_program",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_result_analyte_id",
                table: "lab_eqa_result",
                column: "analyte_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_result_sample_id",
                table: "lab_eqa_result",
                column: "sample_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_result_tenant_id_sample_id_analyte_id",
                table: "lab_eqa_result",
                columns: new[] { "tenant_id", "sample_id", "analyte_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_result_tenant_id_test_code_analyzer_id",
                table: "lab_eqa_result",
                columns: new[] { "tenant_id", "test_code", "analyzer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_round_program_id",
                table: "lab_eqa_round",
                column: "program_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_round_tenant_id_program_id_round_number",
                table: "lab_eqa_round",
                columns: new[] { "tenant_id", "program_id", "round_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_round_tenant_id_status_due_at",
                table: "lab_eqa_round",
                columns: new[] { "tenant_id", "status", "due_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_sample_round_id",
                table: "lab_eqa_sample",
                column: "round_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_sample_tenant_id_barcode",
                table: "lab_eqa_sample",
                columns: new[] { "tenant_id", "barcode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_eqa_sample_tenant_id_round_id_sample_code",
                table: "lab_eqa_sample",
                columns: new[] { "tenant_id", "round_id", "sample_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_method_validation_tenant_id_test_code_analyzer_id_status",
                table: "lab_method_validation",
                columns: new[] { "tenant_id", "test_code", "analyzer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_calibrator_uncertainty_tenant_id_analyzer_id_test_code_valid_from",
                table: "lab_qc_calibrator_uncertainty",
                columns: new[] { "tenant_id", "analyzer_id", "test_code", "valid_from" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_event_tenant_id_analyzer_id_occurred_at",
                table: "lab_qc_event",
                columns: new[] { "tenant_id", "analyzer_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_event_tenant_id_source_source_ref",
                table: "lab_qc_event",
                columns: new[] { "tenant_id", "source", "source_ref" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_risk_tenant_id_test_code_analyzer_id_status",
                table: "lab_qc_risk",
                columns: new[] { "tenant_id", "test_code", "analyzer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_signature_tenant_id_document_type_document_id",
                table: "lab_qc_signature",
                columns: new[] { "tenant_id", "document_type", "document_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_qc_tea_tenant_id_test_code_analyzer_id_valid_to",
                table: "lab_qc_tea",
                columns: new[] { "tenant_id", "test_code", "analyzer_id", "valid_to" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_comparability_study");

            migrationBuilder.DropTable(
                name: "lab_comparability_value");

            migrationBuilder.DropTable(
                name: "lab_eqa_alternative");

            migrationBuilder.DropTable(
                name: "lab_eqa_result");

            migrationBuilder.DropTable(
                name: "lab_method_validation");

            migrationBuilder.DropTable(
                name: "lab_qc_calibrator_uncertainty");

            migrationBuilder.DropTable(
                name: "lab_qc_event");

            migrationBuilder.DropTable(
                name: "lab_qc_risk");

            migrationBuilder.DropTable(
                name: "lab_qc_signature");

            migrationBuilder.DropTable(
                name: "lab_qc_tea");

            migrationBuilder.DropTable(
                name: "lab_eqa_analyte");

            migrationBuilder.DropTable(
                name: "lab_eqa_sample");

            migrationBuilder.DropTable(
                name: "lab_eqa_round");

            migrationBuilder.DropTable(
                name: "lab_eqa_program");

            migrationBuilder.DropColumn(
                name: "is_provisional",
                table: "lab_qc_target");

            migrationBuilder.DropColumn(
                name: "active_rules_json",
                table: "lab_qc_material");

            migrationBuilder.DropColumn(
                name: "previous_material_id",
                table: "lab_qc_material");

            migrationBuilder.DropColumn(
                name: "violations_json",
                table: "lab_analyzer_lockout");
        }
    }
}

using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0014_finance : Migration
    {
        private static readonly string[] NewTables = { "lab_preauth", "lab_preauth_item", "lab_cash_register", "lab_cash_shift", "lab_fiscal_receipt", "lab_finance_export", "lab_performer_invoice", "lab_performer_invoice_line", "lab_performer_evaluation" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "export_batch_id",
                table: "lab_payment",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "register_id",
                table: "lab_payment",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "shift_id",
                table: "lab_payment",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "export_batch_id",
                table: "lab_order_charge",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_cash_register",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    fiscal_mode = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    fiscal_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    adapter_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_lab_cash_register", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_cash_register_department_id",
                        column: x => x.department_id,
                        principalTable: "tn_division",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_finance_export",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    period_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    period_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    charges_count = table.Column<int>(type: "integer", nullable: false),
                    payments_count = table.Column<int>(type: "integer", nullable: false),
                    charges_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    payments_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    payload_json = table.Column<string>(type: "text", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    external_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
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
                    table.PrimaryKey("pk_lab_finance_export", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_fiscal_receipt",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payment_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    register_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    shift_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    fiscal_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    fiscal_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    adapter_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    error_text = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    request_json = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_fiscal_receipt", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_fiscal_receipt_payment_id",
                        column: x => x.payment_id,
                        principalTable: "lab_payment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_performer_evaluation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    performer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    tat_score = table.Column<int>(type: "integer", nullable: false),
                    quality_score = table.Column<int>(type: "integer", nullable: false),
                    service_score = table.Column<int>(type: "integer", nullable: false),
                    price_score = table.Column<int>(type: "integer", nullable: false),
                    total_score = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    metrics_json = table.Column<string>(type: "text", nullable: false),
                    evaluated_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    evaluated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    next_review_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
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
                    table.PrimaryKey("pk_lab_performer_evaluation", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_performer_evaluation_performer_id",
                        column: x => x.performer_id,
                        principalTable: "lab_performer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_performer_invoice",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    performer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    invoice_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    period_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    period_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    expected_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    difference = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reconciled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reconciled_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolve_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    paid_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    paid_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    payment_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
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
                    table.PrimaryKey("pk_lab_performer_invoice", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_performer_invoice_performer_id",
                        column: x => x.performer_id,
                        principalTable: "lab_performer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_preauth",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    payer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_insurance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    authorization_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    requested_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    approved_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    requested_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    requested_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    decided_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    valid_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reject_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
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
                    table.PrimaryKey("pk_lab_preauth", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_preauth_patient_id",
                        column: x => x.patient_id,
                        principalTable: "ord_patient",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_preauth_patient_insurance_id",
                        column: x => x.patient_insurance_id,
                        principalTable: "ord_patient_insurance",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_preauth_payer_id",
                        column: x => x.payer_id,
                        principalTable: "lab_payer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_cash_shift",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    register_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    opened_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    opened_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    opening_cash = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    closing_cash_actual = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    z_report_number = table.Column<int>(type: "integer", nullable: true),
                    z_report_json = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("pk_lab_cash_shift", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_cash_shift_register_id",
                        column: x => x.register_id,
                        principalTable: "lab_cash_register",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_performer_invoice_line",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    invoice_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    send_out_item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    external_order_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    external_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    expected_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    match_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_performer_invoice_line", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_performer_invoice_line_invoice_id",
                        column: x => x.invoice_id,
                        principalTable: "lab_performer_invoice",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_performer_invoice_line_send_out_item_id",
                        column: x => x.send_out_item_id,
                        principalTable: "lab_send_out_item",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_preauth_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    preauth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    is_approved = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_preauth_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_preauth_item_preauth_id",
                        column: x => x.preauth_id,
                        principalTable: "lab_preauth",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_register_department_id",
                table: "lab_cash_register",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_register_tenant_id_code",
                table: "lab_cash_register",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_register_tenant_id_department_id",
                table: "lab_cash_register",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_shift_register_id",
                table: "lab_cash_shift",
                column: "register_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_shift_tenant_id_number",
                table: "lab_cash_shift",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_shift_tenant_id_register_id",
                table: "lab_cash_shift",
                columns: new[] { "tenant_id", "register_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_cash_shift_tenant_id_register_id_status",
                table: "lab_cash_shift",
                columns: new[] { "tenant_id", "register_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_finance_export_tenant_id_number",
                table: "lab_finance_export",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_fiscal_receipt_payment_id",
                table: "lab_fiscal_receipt",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_fiscal_receipt_tenant_id_payment_id",
                table: "lab_fiscal_receipt",
                columns: new[] { "tenant_id", "payment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_fiscal_receipt_tenant_id_shift_id_status",
                table: "lab_fiscal_receipt",
                columns: new[] { "tenant_id", "shift_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_evaluation_performer_id",
                table: "lab_performer_evaluation",
                column: "performer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_evaluation_tenant_id_performer_id",
                table: "lab_performer_evaluation",
                columns: new[] { "tenant_id", "performer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_evaluation_tenant_id_performer_id_year",
                table: "lab_performer_evaluation",
                columns: new[] { "tenant_id", "performer_id", "year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_performer_id",
                table: "lab_performer_invoice",
                column: "performer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_tenant_id_performer_id",
                table: "lab_performer_invoice",
                columns: new[] { "tenant_id", "performer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_tenant_id_performer_id_number",
                table: "lab_performer_invoice",
                columns: new[] { "tenant_id", "performer_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_line_invoice_id",
                table: "lab_performer_invoice_line",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_line_send_out_item_id",
                table: "lab_performer_invoice_line",
                column: "send_out_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_line_tenant_id_invoice_id",
                table: "lab_performer_invoice_line",
                columns: new[] { "tenant_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_performer_invoice_line_tenant_id_send_out_item_id",
                table: "lab_performer_invoice_line",
                columns: new[] { "tenant_id", "send_out_item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_patient_id",
                table: "lab_preauth",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_patient_insurance_id",
                table: "lab_preauth",
                column: "patient_insurance_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_payer_id",
                table: "lab_preauth",
                column: "payer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_tenant_id_number",
                table: "lab_preauth",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_tenant_id_patient_id",
                table: "lab_preauth",
                columns: new[] { "tenant_id", "patient_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_tenant_id_patient_insurance_id",
                table: "lab_preauth",
                columns: new[] { "tenant_id", "patient_insurance_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_tenant_id_payer_id",
                table: "lab_preauth",
                columns: new[] { "tenant_id", "payer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_tenant_id_payer_id_status",
                table: "lab_preauth",
                columns: new[] { "tenant_id", "payer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_item_preauth_id",
                table: "lab_preauth_item",
                column: "preauth_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_preauth_item_tenant_id_preauth_id",
                table: "lab_preauth_item",
                columns: new[] { "tenant_id", "preauth_id" });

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
                name: "lab_cash_shift");

            migrationBuilder.DropTable(
                name: "lab_finance_export");

            migrationBuilder.DropTable(
                name: "lab_fiscal_receipt");

            migrationBuilder.DropTable(
                name: "lab_performer_evaluation");

            migrationBuilder.DropTable(
                name: "lab_performer_invoice_line");

            migrationBuilder.DropTable(
                name: "lab_preauth_item");

            migrationBuilder.DropTable(
                name: "lab_cash_register");

            migrationBuilder.DropTable(
                name: "lab_performer_invoice");

            migrationBuilder.DropTable(
                name: "lab_preauth");

            migrationBuilder.DropColumn(
                name: "export_batch_id",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "register_id",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "shift_id",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "export_batch_id",
                table: "lab_order_charge");
        }
    }
}

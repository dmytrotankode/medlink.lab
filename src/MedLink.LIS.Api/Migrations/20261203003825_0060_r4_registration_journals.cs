using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0060_r4_registration_journals : Migration
    {
        private static readonly string[] TenantTables = { "lab_reg_journal", "lab_reg_entry" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_reg_journal",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    lab_section_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    number_mask = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reset_period = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    form_basis = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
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
                    table.PrimaryKey("pk_lab_reg_journal", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_reg_journal_lab_section_id",
                        column: x => x.lab_section_id,
                        principalTable: "lab_section",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lab_reg_entry",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    journal_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sequence_value = table.Column<long>(type: "bigint", nullable: false),
                    period_key = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reg_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    registered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    source_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source_ref = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    patient_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    origin = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    barcodes = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    tests_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    results_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    executor_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    note = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    corrects_entry_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    correction_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    registered_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_reg_entry", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_reg_entry_journal_id",
                        column: x => x.journal_id,
                        principalTable: "lab_reg_journal",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_journal_id",
                table: "lab_reg_entry",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "period_key", "sequence_value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_registered_at",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "registered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_source_kind_source_ref",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "source_kind", "source_ref" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_order_id",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_journal_lab_section_id",
                table: "lab_reg_journal",
                column: "lab_section_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_journal_tenant_id_code",
                table: "lab_reg_journal",
                columns: new[] { "tenant_id", "code" },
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
                name: "lab_reg_entry");

            migrationBuilder.DropTable(
                name: "lab_reg_journal");
        }
    }
}

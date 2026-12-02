using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0049_fx_bi_epi_signals : Migration
    {
        private static readonly string[] TenantTables = { "lab_epi_signal", "lab_epi_signal_rule" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_epi_signal",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    phenotype = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    organism_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    organism_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ward = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    window_start = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    window_end = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    isolate_count = table.Column<int>(type: "integer", nullable: false),
                    min_isolates = table.Column<int>(type: "integer", nullable: false),
                    window_days = table.Column<int>(type: "integer", nullable: false),
                    isolate_ids = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    detected_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    reviewed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    notified_count = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_epi_signal", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_epi_signal_rule",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    phenotype = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    min_isolates = table.Column<int>(type: "integer", nullable: false),
                    window_days = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_lab_epi_signal_rule", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_epi_signal_tenant_id_phenotype_organism_code_ward",
                table: "lab_epi_signal",
                columns: new[] { "tenant_id", "phenotype", "organism_code", "ward" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_epi_signal_tenant_id_status_detected_at",
                table: "lab_epi_signal",
                columns: new[] { "tenant_id", "status", "detected_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_epi_signal_rule_tenant_id_phenotype",
                table: "lab_epi_signal_rule",
                columns: new[] { "tenant_id", "phenotype" },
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
                name: "lab_epi_signal");

            migrationBuilder.DropTable(
                name: "lab_epi_signal_rule");
        }
    }
}

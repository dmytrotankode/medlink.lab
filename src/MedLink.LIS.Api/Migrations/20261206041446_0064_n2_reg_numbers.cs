using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0064_n2_reg_numbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value",
                table: "lab_reg_entry");

            migrationBuilder.AddColumn<string>(
                name: "qc_enforcement_mode",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "BLOCK");

            migrationBuilder.AddColumn<bool>(
                name: "qc_reroute_on_fail",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "receive_allows_uncollected",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "skip_reception_sources",
                table: "lab_settings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reg_entry_id",
                table: "lab_section_journal_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_reason",
                table: "lab_section_journal_entry",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "allow_manual",
                table: "lab_reg_journal",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "assign_on",
                table: "lab_reg_journal",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ORDER_CREATED");

            migrationBuilder.AddColumn<int>(
                name: "backdate_max_hours",
                table: "lab_reg_journal",
                type: "integer",
                nullable: false,
                defaultValue: 720);

            migrationBuilder.AddColumn<string>(
                name: "manual_pattern",
                table: "lab_reg_journal",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "print_columns_json",
                table: "lab_reg_journal",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reuse_freed",
                table: "lab_reg_journal",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "MANUAL_CONFIRM");

            migrationBuilder.AddColumn<string>(
                name: "active_number",
                table: "lab_reg_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "annul_reason",
                table: "lab_reg_entry",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "annulled_at",
                table: "lab_reg_entry",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "annulled_by_id",
                table: "lab_reg_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "backdate_reason",
                table: "lab_reg_entry",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "biomaterial",
                table: "lab_reg_entry",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_backdated",
                table: "lab_reg_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "number_changed",
                table: "lab_reg_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "number_source",
                table: "lab_reg_entry",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "AUTO");

            migrationBuilder.AddColumn<DateTime>(
                name: "recorded_at",
                table: "lab_reg_entry",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "lab_reg_entry",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ACTIVE");

            migrationBuilder.AddColumn<string>(
                name: "mode",
                table: "lab_analyzer_lockout",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "BLOCK");

            migrationBuilder.CreateTable(
                name: "lab_reg_number_change",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entry_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    journal_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    old_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    new_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    old_period_key = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    new_period_key = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason_text = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    changed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    changed_by_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_reg_number_change", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_reg_number_change_entry_id",
                        column: x => x.entry_id,
                        principalTable: "lab_reg_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // RN1: наявні записи — активні, номер активного запису й час внесення = фактичний час
            migrationBuilder.Sql("UPDATE lab_reg_entry SET active_number = reg_number, recorded_at = registered_at WHERE active_number IS NULL;");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_active_number",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "period_key", "active_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_reg_number",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "period_key", "reg_number" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "period_key", "sequence_value" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_number_change_entry_id",
                table: "lab_reg_number_change",
                column: "entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_number_change_tenant_id_journal_id_old_period_key_old_number",
                table: "lab_reg_number_change",
                columns: new[] { "tenant_id", "journal_id", "old_period_key", "old_number" });
            MigrationHelpers.EnableRls(migrationBuilder, "lab_reg_number_change");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.DisableRls(migrationBuilder, "lab_reg_number_change");
            migrationBuilder.DropTable(
                name: "lab_reg_number_change");

            migrationBuilder.DropIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_active_number",
                table: "lab_reg_entry");

            migrationBuilder.DropIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_reg_number",
                table: "lab_reg_entry");

            migrationBuilder.DropIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "qc_enforcement_mode",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "qc_reroute_on_fail",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "receive_allows_uncollected",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "skip_reception_sources",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "reg_entry_id",
                table: "lab_section_journal_entry");

            migrationBuilder.DropColumn(
                name: "status_reason",
                table: "lab_section_journal_entry");

            migrationBuilder.DropColumn(
                name: "allow_manual",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "assign_on",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "backdate_max_hours",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "manual_pattern",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "print_columns_json",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "reuse_freed",
                table: "lab_reg_journal");

            migrationBuilder.DropColumn(
                name: "active_number",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "annul_reason",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "annulled_at",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "annulled_by_id",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "backdate_reason",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "biomaterial",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "is_backdated",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "number_changed",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "number_source",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "recorded_at",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "status",
                table: "lab_reg_entry");

            migrationBuilder.DropColumn(
                name: "mode",
                table: "lab_analyzer_lockout");

            migrationBuilder.CreateIndex(
                name: "ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value",
                table: "lab_reg_entry",
                columns: new[] { "tenant_id", "journal_id", "period_key", "sequence_value" },
                unique: true);
        }
    }
}

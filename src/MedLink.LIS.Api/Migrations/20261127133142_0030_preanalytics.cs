using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0030_preanalytics : Migration
    {
        private static readonly string[] TenantTables =
        [
            "lab_order_consent",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "execution_weekdays",
                table: "lab_test_definition",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "turnaround_hours",
                table: "lab_test_definition",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "duplicate_order_window_hours",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<bool>(
                name: "require_transfer_consent",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "require_two_patient_identifiers",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "planned_ready_at",
                table: "lab_order_test",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "patient_id_method",
                table: "lab_order_sample",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_order_consent",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    recipient_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    recipient_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    granted = table.Column<bool>(type: "boolean", nullable: false),
                    method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    document_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    recorded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    recorded_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_order_consent", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_order_consent_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_consent_order_id",
                table: "lab_order_consent",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_consent_tenant_id_order_id_recipient_kind",
                table: "lab_order_consent",
                columns: new[] { "tenant_id", "order_id", "recipient_kind" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_order_consent");

            migrationBuilder.DropColumn(
                name: "execution_weekdays",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "turnaround_hours",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "duplicate_order_window_hours",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "require_transfer_consent",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "require_two_patient_identifiers",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "planned_ready_at",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "patient_id_method",
                table: "lab_order_sample");
        }
    }
}

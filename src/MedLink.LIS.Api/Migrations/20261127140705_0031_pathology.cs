using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0031_pathology : Migration
    {
        private static readonly string[] TenantTables =
        [
            "lab_path_archive_task",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "reagent_expiry",
                table: "lab_path_slide",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reagent_lot_id",
                table: "lab_path_slide",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "wsi_image_id",
                table: "lab_path_slide",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_path_archive_task",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    issue_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    block_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    assignee_role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    text = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    due_back = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    closed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    close_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_archive_task", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_archive_task_tenant_id_issue_id_kind",
                table: "lab_path_archive_task",
                columns: new[] { "tenant_id", "issue_id", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_archive_task_tenant_id_status",
                table: "lab_path_archive_task",
                columns: new[] { "tenant_id", "status" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_path_archive_task");

            migrationBuilder.DropColumn(
                name: "reagent_expiry",
                table: "lab_path_slide");

            migrationBuilder.DropColumn(
                name: "reagent_lot_id",
                table: "lab_path_slide");

            migrationBuilder.DropColumn(
                name: "wsi_image_id",
                table: "lab_path_slide");
        }
    }
}

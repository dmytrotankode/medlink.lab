using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0032_connector : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "analysis_start_source",
                table: "lab_order_test",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "analysis_started_at",
                table: "lab_order_test",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "update_status",
                table: "lab_connector_installation",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "update_status_at",
                table: "lab_connector_installation",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "driver_config_json",
                table: "lab_analyzer",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "analysis_start_source",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "analysis_started_at",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "update_status",
                table: "lab_connector_installation");

            migrationBuilder.DropColumn(
                name: "update_status_at",
                table: "lab_connector_installation");

            migrationBuilder.DropColumn(
                name: "driver_config_json",
                table: "lab_analyzer");
        }
    }
}

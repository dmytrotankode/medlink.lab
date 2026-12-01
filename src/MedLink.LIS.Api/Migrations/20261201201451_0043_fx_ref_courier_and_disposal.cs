using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0043_fx_ref_courier_and_disposal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "commission_json",
                table: "lab_sample_disposal_act",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "signed_at",
                table: "lab_sample_disposal_act",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "lab_sample_disposal_act",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "courier_employee_id",
                table: "lab_courier_route",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "commission_json",
                table: "lab_sample_disposal_act");

            migrationBuilder.DropColumn(
                name: "signed_at",
                table: "lab_sample_disposal_act");

            migrationBuilder.DropColumn(
                name: "status",
                table: "lab_sample_disposal_act");

            migrationBuilder.DropColumn(
                name: "courier_employee_id",
                table: "lab_courier_route");
        }
    }
}

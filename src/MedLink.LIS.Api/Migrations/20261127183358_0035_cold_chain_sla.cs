using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0035_cold_chain_sla : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cold_chain_note",
                table: "lab_order_sample",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_cold_chain_violated",
                table: "lab_order_sample",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "receipt_temperature_c",
                table: "lab_order_sample",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "sla_breached_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cold_chain_note",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "is_cold_chain_violated",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "receipt_temperature_c",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "sla_breached_at",
                table: "lab_order");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0043_fxreg_cash_terminal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "card_mask",
                table: "lab_payment",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cash_received",
                table: "lab_payment",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "terminal_auth_code",
                table: "lab_payment",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "terminal_rrn",
                table: "lab_payment",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_ref",
                table: "lab_fiscal_receipt",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fiscal_shift_ref",
                table: "lab_cash_shift",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "card_mask",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "cash_received",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "terminal_auth_code",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "terminal_rrn",
                table: "lab_payment");

            migrationBuilder.DropColumn(
                name: "external_ref",
                table: "lab_fiscal_receipt");

            migrationBuilder.DropColumn(
                name: "fiscal_shift_ref",
                table: "lab_cash_shift");
        }
    }
}

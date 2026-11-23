using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0022_profile_item_default_selected_parameter_dilution : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_default_selected",
                table: "lab_test_profile_item",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "requires_dilution",
                table: "lab_analyzer_parameter_map",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_default_selected",
                table: "lab_test_profile_item");

            migrationBuilder.DropColumn(
                name: "requires_dilution",
                table: "lab_analyzer_parameter_map");
        }
    }
}

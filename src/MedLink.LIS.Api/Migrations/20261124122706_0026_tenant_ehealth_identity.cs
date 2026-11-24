using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0026_tenant_ehealth_identity : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ehealth_client_id",
                table: "tn_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ehealth_legal_entity_id",
                table: "tn_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ehealth_client_id",
                table: "tn_settings");

            migrationBuilder.DropColumn(
                name: "ehealth_legal_entity_id",
                table: "tn_settings");
        }
    }
}

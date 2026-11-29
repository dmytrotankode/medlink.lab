using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0030_ehealth_organization_index : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_ehd_speciality_organization_id",
                table: "ehd_speciality",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_health_care_service_organization_id",
                table: "ehd_health_care_service",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_organization_id",
                table: "ehd_employee",
                column: "organization_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ehd_speciality_organization_id",
                table: "ehd_speciality");

            migrationBuilder.DropIndex(
                name: "ix_ehd_health_care_service_organization_id",
                table: "ehd_health_care_service");

            migrationBuilder.DropIndex(
                name: "ix_ehd_employee_organization_id",
                table: "ehd_employee");
        }
    }
}

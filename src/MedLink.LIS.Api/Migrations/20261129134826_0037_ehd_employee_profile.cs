using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0037_ehd_employee_profile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ehd_employee_profile",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ehealth_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_employee_profile", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_employee_profile_employee_id",
                        column: x => x.employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_profile_employee_id",
                table: "ehd_employee_profile",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_profile_organization_id",
                table: "ehd_employee_profile",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_profile_organization_id_employee_id_code",
                table: "ehd_employee_profile",
                columns: new[] { "organization_id", "employee_id", "code" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE, DELETE ON ehd_employee_profile TO lab_app;
                """);
            migrationBuilder.Sql("ALTER TABLE ehd_employee_profile ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE ehd_employee_profile FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"""
                CREATE POLICY {MigrationHelpers.PolicyName} ON ehd_employee_profile
                USING (lis_tenant_guard() AND organization_id = lis_current_tenant()::text)
                WITH CHECK (lis_tenant_guard() AND organization_id = lis_current_tenant()::text);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ehd_employee_profile");
        }
    }
}

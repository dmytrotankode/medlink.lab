using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0032_address_phone_organization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "organization_id",
                table: "ehd_phone",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "organization_id",
                table: "ehd_address",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_phone_organization_id",
                table: "ehd_phone",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_address_organization_id",
                table: "ehd_address",
                column: "organization_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ehd_address_organization_id",
                table: "ehd_address",
                column: "organization_id",
                principalTable: "org_organization",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ehd_phone_organization_id",
                table: "ehd_phone",
                column: "organization_id",
                principalTable: "org_organization",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            foreach (var table in new[] { "ehd_address", "ehd_phone" })
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"""
                    CREATE POLICY {MigrationHelpers.PolicyName} ON {table}
                    USING (lis_tenant_guard() AND organization_id = lis_current_tenant()::text)
                    WITH CHECK (lis_tenant_guard() AND organization_id = lis_current_tenant()::text);
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "ehd_address", "ehd_phone" })
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS {MigrationHelpers.PolicyName} ON {table};");
                migrationBuilder.Sql($"ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;");
            }

            migrationBuilder.DropForeignKey(
                name: "fk_ehd_address_organization_id",
                table: "ehd_address");

            migrationBuilder.DropForeignKey(
                name: "fk_ehd_phone_organization_id",
                table: "ehd_phone");

            migrationBuilder.DropIndex(
                name: "ix_ehd_phone_organization_id",
                table: "ehd_phone");

            migrationBuilder.DropIndex(
                name: "ix_ehd_address_organization_id",
                table: "ehd_address");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "ehd_phone");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "ehd_address");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <summary>
    /// Адреса МІС переїжджає з org_organization у власну таблицю mis_organization_address.
    /// Так збережена адреса більше не означає імпортовану організацію.
    /// </summary>
    public partial class _0034_mis_organization_address : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mis_organization_address",
                columns: table => new
                {
                    mis_organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    base_url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mis_organization_address", x => x.mis_organization_id);
                });

            // Наявні адреси переносяться до нової таблиці, включно з рядками-заглушками, які створила адреса.
            migrationBuilder.Sql("""
                INSERT INTO mis_organization_address (mis_organization_id, base_url, created_on, modified_on)
                SELECT id::text, mis_base_url, COALESCE(created_on, now()), modified_on
                FROM org_organization
                WHERE mis_base_url IS NOT NULL AND btrim(mis_base_url) <> ''
                ON CONFLICT (mis_organization_id) DO NOTHING;
                """);

            migrationBuilder.DropColumn(
                name: "mis_base_url",
                table: "org_organization");

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON mis_organization_address TO lab_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "mis_base_url",
                table: "org_organization",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE org_organization o
                SET mis_base_url = a.base_url
                FROM mis_organization_address a
                WHERE a.mis_organization_id = o.id::text;
                """);

            migrationBuilder.DropTable(
                name: "mis_organization_address");
        }
    }
}

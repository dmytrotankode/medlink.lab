using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0019_seed_marker_reference_layer_source : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "lab_reference_layer",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_seed_marker",
                columns: table => new
                {
                    code = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applied_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_seed_marker", x => new { x.tenant_id, x.code });
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_seed_marker_tenant_id",
                table: "lab_seed_marker",
                column: "tenant_id");

            MigrationHelpers.EnableRls(migrationBuilder, "lab_seed_marker");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON lab_seed_marker TO lab_app;");
            migrationBuilder.Sql("ALTER TABLE lab_seed_marker OWNER TO lab_migrator;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.DisableRls(migrationBuilder, "lab_seed_marker");

            migrationBuilder.DropTable(
                name: "lab_seed_marker");

            migrationBuilder.DropColumn(
                name: "source",
                table: "lab_reference_layer");
        }
    }
}

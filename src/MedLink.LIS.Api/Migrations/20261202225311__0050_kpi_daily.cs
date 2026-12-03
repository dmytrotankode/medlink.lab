using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0050_kpi_daily : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_kpi_daily",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    day = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    metric = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dim = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    dim2 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    cnt = table.Column<int>(type: "integer", nullable: false),
                    sum_value = table.Column<double>(type: "double precision", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_kpi_daily", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_kpi_daily_tenant_id_metric_day",
                table: "lab_kpi_daily",
                columns: new[] { "tenant_id", "metric", "day" });

            MigrationHelpers.EnableRls(migrationBuilder, "lab_kpi_daily");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.DisableRls(migrationBuilder, "lab_kpi_daily");

            migrationBuilder.DropTable(
                name: "lab_kpi_daily");
        }
    }
}

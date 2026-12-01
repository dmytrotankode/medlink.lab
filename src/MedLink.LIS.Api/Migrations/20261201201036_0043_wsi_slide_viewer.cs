using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0043_wsi_slide_viewer : Migration
    {
        private static readonly string[] TenantTables = { "lab_path_slide_image", "lab_path_slide_annotation" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "slide_id",
                table: "lab_order_attachment",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_path_slide_annotation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    slide_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    image_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    points = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    label = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    color = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    length_um = table.Column<double>(type: "double precision", nullable: true),
                    area_um2 = table.Column<double>(type: "double precision", nullable: true),
                    author_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    author_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_slide_annotation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_path_slide_image",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    slide_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    attachment_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_on_disk = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    width = table.Column<int>(type: "integer", nullable: true),
                    height = table.Column<int>(type: "integer", nullable: true),
                    tile_size = table.Column<int>(type: "integer", nullable: false),
                    overlap = table.Column<int>(type: "integer", nullable: false),
                    levels = table.Column<int>(type: "integer", nullable: true),
                    mpp_x = table.Column<double>(type: "double precision", nullable: true),
                    mpp_y = table.Column<double>(type: "double precision", nullable: true),
                    objective_power = table.Column<int>(type: "integer", nullable: true),
                    error_text = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ready_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_path_slide_image", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_annotation_tenant_id_order_id",
                table: "lab_path_slide_annotation",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_annotation_tenant_id_slide_id",
                table: "lab_path_slide_annotation",
                columns: new[] { "tenant_id", "slide_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_image_tenant_id_attachment_id",
                table: "lab_path_slide_image",
                columns: new[] { "tenant_id", "attachment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_path_slide_image_tenant_id_slide_id",
                table: "lab_path_slide_image",
                columns: new[] { "tenant_id", "slide_id" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_path_slide_annotation");

            migrationBuilder.DropTable(
                name: "lab_path_slide_image");

            migrationBuilder.DropColumn(
                name: "slide_id",
                table: "lab_order_attachment");
        }
    }
}

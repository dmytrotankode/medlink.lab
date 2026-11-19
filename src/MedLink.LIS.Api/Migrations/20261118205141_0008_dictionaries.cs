using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0008_dictionaries : Migration
    {
        private static readonly string[] NewTables = { "lab_unit", "lab_unit_conversion", "lab_age_group", "lab_rejection_reason", "lab_cancel_reason", "lab_test_synonym", "lab_work_calendar", "lab_reagent_item" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "lab_test_profile",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "lab_test_definition",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unit_id",
                table: "lab_test_definition",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "age_group_id",
                table: "lab_reference_layer",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unit_id",
                table: "lab_reference_layer",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reagent_item_id",
                table: "lab_reagent_lot",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reject_reason_code",
                table: "lab_order_sample",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancel_reason_code",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lab_age_group",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    age_from = table.Column<double>(type: "double precision", nullable: false),
                    age_to = table.Column<double>(type: "double precision", nullable: false),
                    age_unit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_age_group", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_cancel_reason",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_cancel_reason", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_reagent_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    manufacturer = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    catalog_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    storage = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    minimum_tests = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_reagent_item", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_rejection_reason",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requires_recollection = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_rejection_reason", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_test_synonym",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    synonym = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_test_synonym", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_unit",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    full_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    dimension = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    system_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_unit", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_work_calendar",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    day = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_work_calendar", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_unit_conversion",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    from_unit_id = table.Column<int>(type: "integer", nullable: false),
                    to_unit_id = table.Column<int>(type: "integer", nullable: false),
                    factor = table.Column<double>(type: "double precision", nullable: false),
                    offset = table.Column<double>(type: "double precision", nullable: false),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_unit_conversion", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_unit_conversion_from_unit_id",
                        column: x => x.from_unit_id,
                        principalTable: "lab_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lab_unit_conversion_to_unit_id",
                        column: x => x.to_unit_id,
                        principalTable: "lab_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_test_definition_unit_id",
                table: "lab_test_definition",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_age_group_tenant_id_code",
                table: "lab_age_group",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_cancel_reason_tenant_id_code",
                table: "lab_cancel_reason",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_reagent_item_tenant_id_code",
                table: "lab_reagent_item",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_rejection_reason_tenant_id_code",
                table: "lab_rejection_reason",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_test_synonym_tenant_id_test_code_synonym",
                table: "lab_test_synonym",
                columns: new[] { "tenant_id", "test_code", "synonym" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_unit_tenant_id_code",
                table: "lab_unit",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_unit_conversion_from_unit_id",
                table: "lab_unit_conversion",
                column: "from_unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_unit_conversion_tenant_id_test_code_from_unit_id_to_unit_id",
                table: "lab_unit_conversion",
                columns: new[] { "tenant_id", "test_code", "from_unit_id", "to_unit_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_unit_conversion_to_unit_id",
                table: "lab_unit_conversion",
                column: "to_unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_work_calendar_tenant_id_day",
                table: "lab_work_calendar",
                columns: new[] { "tenant_id", "day" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_lab_test_definition_unit_id",
                table: "lab_test_definition",
                column: "unit_id",
                principalTable: "lab_unit",
                principalColumn: "id");

            foreach (var table in NewTables)
            {
                MigrationHelpers.EnableRls(migrationBuilder, table);
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO lab_app;");
                migrationBuilder.Sql($"ALTER TABLE {table} OWNER TO lab_migrator;");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in NewTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropForeignKey(
                name: "fk_lab_test_definition_unit_id",
                table: "lab_test_definition");

            migrationBuilder.DropTable(
                name: "lab_age_group");

            migrationBuilder.DropTable(
                name: "lab_cancel_reason");

            migrationBuilder.DropTable(
                name: "lab_reagent_item");

            migrationBuilder.DropTable(
                name: "lab_rejection_reason");

            migrationBuilder.DropTable(
                name: "lab_test_synonym");

            migrationBuilder.DropTable(
                name: "lab_unit_conversion");

            migrationBuilder.DropTable(
                name: "lab_work_calendar");

            migrationBuilder.DropTable(
                name: "lab_unit");

            migrationBuilder.DropIndex(
                name: "ix_lab_test_definition_unit_id",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "lab_test_profile");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "unit_id",
                table: "lab_test_definition");

            migrationBuilder.DropColumn(
                name: "age_group_id",
                table: "lab_reference_layer");

            migrationBuilder.DropColumn(
                name: "unit_id",
                table: "lab_reference_layer");

            migrationBuilder.DropColumn(
                name: "reagent_item_id",
                table: "lab_reagent_lot");

            migrationBuilder.DropColumn(
                name: "reject_reason_code",
                table: "lab_order_sample");

            migrationBuilder.DropColumn(
                name: "cancel_reason_code",
                table: "lab_order");
        }
    }
}

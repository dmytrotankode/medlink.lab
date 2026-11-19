using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0018_shared_system_dictionaries : Migration
    {
        private static readonly string[] SharedTables =
        {
            "lab_biomaterial_type", "lab_tube_type", "lab_method_type",
            "lab_analyzer_type", "lab_micro_organism", "lab_antibiotic"
        };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in SharedTables)
            {
                MigrationHelpers.DisableRls(migrationBuilder, table);
                migrationBuilder.Sql($"ALTER TABLE {table} ALTER COLUMN tenant_id DROP NOT NULL;");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in SharedTables)
            {
                migrationBuilder.Sql($"""
                    DO $$
                    BEGIN
                        IF EXISTS (SELECT 1 FROM {table} WHERE tenant_id IS NULL) THEN
                            RAISE EXCEPTION 'Відкат 0018_shared_system_dictionaries неможливий: таблиця {table} має рядки без tenant_id';
                        END IF;
                    END
                    $$;
                    """);
            }
            foreach (var table in SharedTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ALTER COLUMN tenant_id SET NOT NULL;");
                MigrationHelpers.EnableRls(migrationBuilder, table);
            }
        }
    }
}

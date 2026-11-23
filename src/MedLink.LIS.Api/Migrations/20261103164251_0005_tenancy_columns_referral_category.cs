using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0005_tenancy_columns_referral_category : Migration
    {
            protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE tn_requisites ADD COLUMN IF NOT EXISTS logo_url text;");
            migrationBuilder.Sql("ALTER TABLE tn_settings ADD COLUMN IF NOT EXISTS date_format character varying(32);");
            migrationBuilder.Sql("ALTER TABLE tn_settings ADD COLUMN IF NOT EXISTS status_color_markers text;");
            migrationBuilder.Sql("ALTER TABLE tn_settings ADD COLUMN IF NOT EXISTS criticality_color_markers text;");
            migrationBuilder.Sql("ALTER TABLE tn_settings ADD COLUMN IF NOT EXISTS default_form_language character varying(8);");
            migrationBuilder.Sql("ALTER TABLE tn_tenant ADD COLUMN IF NOT EXISTS time_zone character varying(64) NOT NULL DEFAULT 'Europe/Kyiv';");
            migrationBuilder.Sql("ALTER TABLE tn_tenant ADD COLUMN IF NOT EXISTS created_at timestamp with time zone NOT NULL DEFAULT now();");
            migrationBuilder.Sql("ALTER TABLE id_membership ADD COLUMN IF NOT EXISTS created_at timestamp with time zone NOT NULL DEFAULT now();");
            migrationBuilder.Sql("ALTER TABLE id_membership ADD COLUMN IF NOT EXISTS role_id uuid;");

            var roleCaptions = string.Join(" ", System.Linq.Enumerable.Select(MedLink.LIS.Api.Data.Seed.RightsSeedHelper.Security.LabRoles, r => $"WHEN '{r.Code.Replace("'", "''")}' THEN '{r.Caption.Replace("'", "''")}'"));
            var activeState = (int)global::Core.Base.Data.RecordState.Active;
            migrationBuilder.Sql($$"""
                DO $$
                DECLARE tenants uuid[];
                DECLARE t uuid;
                BEGIN
                    PERFORM set_config('app.tenant_enumeration', 'on', true);
                    SELECT coalesce(array_agg(id), '{}') INTO tenants FROM tn_tenant;
                    PERFORM set_config('app.tenant_enumeration', '', true);
                    FOREACH t IN ARRAY tenants LOOP
                        PERFORM set_config('app.tenant_id', t::text, true);
                        UPDATE id_membership m SET role_id = x.role_id::uuid
                        FROM (
                            SELECT s.employee_id, min(pr.role_id) AS role_id
                            FROM lab_employee_settings s
                            JOIN sys_profile p ON p.caption = CASE s.lab_role {{roleCaptions}} END AND p.record_state = {{activeState}}
                            JOIN sys_profile_role pr ON pr.profile_id = p.id AND pr.record_state = {{activeState}}
                            WHERE s.tenant_id = t
                            GROUP BY s.employee_id
                            HAVING count(*) = 1
                        ) x
                        WHERE x.employee_id = m.id::text AND m.tenant_id = t AND m.role_id IS NULL;
                    END LOOP;
                    PERFORM set_config('app.tenant_id', '', true);
                END
                $$;
                """);

            migrationBuilder.Sql("ALTER TABLE id_membership ALTER COLUMN role_id SET NOT NULL;");

            foreach (var table in new[] { "tn_tenant", "tn_settings", "tn_requisites", "id_membership", "id_membership_division" })
            {
                migrationBuilder.Sql(IfColumn(table, "created_on", $"ALTER TABLE {table} ALTER COLUMN created_on SET DEFAULT now();"));
                migrationBuilder.Sql(IfColumn(table, "record_state", $"ALTER TABLE {table} ALTER COLUMN record_state SET DEFAULT {MedLink.LIS.Api.Data.Entities.RecordStates.Active};"));
            }

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS ehe_medical_referral_category (
                    id character varying(64) NOT NULL,
                    code text,
                    name text,
                    ehealth_code text,
                    is_used_in_ehealth boolean NOT NULL,
                    tenant_id uuid NOT NULL,
                    created_on timestamp without time zone NOT NULL,
                    created_by character varying(64) NOT NULL,
                    modified_on timestamp without time zone,
                    modified_by character varying(64) NOT NULL,
                    record_state integer NOT NULL,
                    CONSTRAINT pk_ehe_medical_referral_category PRIMARY KEY (id)
                );
                """);
            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS ix_ehe_medical_referral_category_tenant_id ON ehe_medical_referral_category (tenant_id);");

            Data.MigrationHelpers.EnableRls(migrationBuilder, "ehe_medical_referral_category");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON ehe_medical_referral_category TO lab_app;");
            migrationBuilder.Sql("ALTER TABLE ehe_medical_referral_category OWNER TO lab_migrator;");
        }

            protected override void Down(MigrationBuilder migrationBuilder)
        {
            Data.MigrationHelpers.DisableRls(migrationBuilder, "ehe_medical_referral_category");

            migrationBuilder.DropTable(
                name: "ehe_medical_referral_category");

            foreach (var table in new[] { "tn_tenant", "tn_settings", "tn_requisites", "id_membership", "id_membership_division" })
            {
                migrationBuilder.Sql(IfColumn(table, "created_on", $"ALTER TABLE {table} ALTER COLUMN created_on DROP DEFAULT;"));
                migrationBuilder.Sql(IfColumn(table, "record_state", $"ALTER TABLE {table} ALTER COLUMN record_state DROP DEFAULT;"));
            }

            migrationBuilder.DropColumn(
                name: "role_id",
                table: "id_membership");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "id_membership");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "tn_tenant");

            migrationBuilder.DropColumn(
                name: "time_zone",
                table: "tn_tenant");

            migrationBuilder.DropColumn(
                name: "default_form_language",
                table: "tn_settings");

            migrationBuilder.DropColumn(
                name: "criticality_color_markers",
                table: "tn_settings");

            migrationBuilder.DropColumn(
                name: "status_color_markers",
                table: "tn_settings");

            migrationBuilder.DropColumn(
                name: "date_format",
                table: "tn_settings");

            migrationBuilder.DropColumn(
                name: "logo_url",
                table: "tn_requisites");
        }

        private static string IfColumn(string table, string column, string statement) => $$"""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = '{{table}}' AND column_name = '{{column}}') THEN
                    {{statement}}
                END IF;
            END
            $$;
            """;
    }
}

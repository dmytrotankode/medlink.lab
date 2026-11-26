using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0028_employee_roles_multi_value : Migration
    {
        private const string LogisticsManagerName = "Ткаченко Андрій Миколайович";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_org_employee_position_type_id",
                table: "org_employee");

            migrationBuilder.RenameIndex(
                name: "ix_org_employee_position_type_id",
                table: "org_employee",
                newName: "ix_org_employee_position_type_ids");

            migrationBuilder.Sql("ALTER TABLE org_employee ALTER COLUMN position_type_id TYPE character varying(64)[] USING ARRAY[position_type_id]::character varying(64)[];");
            migrationBuilder.Sql("ALTER TABLE lab_employee_settings ALTER COLUMN lab_role TYPE character varying(32)[] USING ARRAY[lab_role]::character varying(32)[];");
            migrationBuilder.Sql("ALTER TABLE id_membership ALTER COLUMN role_id TYPE uuid[] USING ARRAY[role_id]::uuid[];");

            migrationBuilder.Sql(ForEachTenant($$"""
                UPDATE lab_employee_settings s
                SET lab_role = CASE WHEN e.caption = '{{LogisticsManagerName}}' THEN ARRAY['LOGISTICS_MAN'] ELSE ARRAY['COURIER'] END::character varying(32)[]
                FROM org_employee e
                WHERE e.id = s.employee_id AND s.tenant_id = t AND s.lab_role = ARRAY['LOGISTICS_COURIER']::character varying(32)[];
                """));
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            var technician = MedLink.LIS.Api.Data.Seed.RightsSeedHelper.Security.ForRole("LAB_TECHNICIAN")!.Caption.Replace("'", "''");
            var activeState = (int)global::Core.Base.Data.RecordState.Active;
            migrationBuilder.Sql(ForEachTenant($$"""
                UPDATE lab_employee_settings SET lab_role = ARRAY['LOGISTICS_COURIER']::character varying(32)[]
                WHERE tenant_id = t AND lab_role[1] IN ('COURIER', 'LOGISTICS_MAN');
                UPDATE lab_employee_settings SET lab_role = ARRAY['LAB_TECHNICIAN']::character varying(32)[]
                WHERE tenant_id = t AND cardinality(lab_role) = 0;
                UPDATE org_employee SET position_type_id = ARRAY[(SELECT r.id FROM cmn_enum_record r WHERE r.enum_type = 'OrgPositionType' AND r.code = '0003')]::character varying(64)[]
                WHERE tenant_id = t AND cardinality(position_type_id) = 0;
                UPDATE id_membership SET role_id = ARRAY[(
                    SELECT min(pr.role_id::text)::uuid FROM sys_profile p
                    JOIN sys_profile_role pr ON pr.profile_id = p.id AND pr.record_state = {{activeState}}
                    WHERE p.caption = '{{technician}}' AND p.record_state = {{activeState}})]::uuid[]
                WHERE tenant_id = t AND cardinality(role_id) = 0;
                """));

            migrationBuilder.Sql("ALTER TABLE id_membership ALTER COLUMN role_id TYPE uuid USING role_id[1];");
            migrationBuilder.Sql("ALTER TABLE lab_employee_settings ALTER COLUMN lab_role TYPE character varying(32) USING lab_role[1];");
            migrationBuilder.Sql("ALTER TABLE org_employee ALTER COLUMN position_type_id TYPE character varying(64) USING position_type_id[1];");

            migrationBuilder.RenameIndex(
                name: "ix_org_employee_position_type_ids",
                table: "org_employee",
                newName: "ix_org_employee_position_type_id");

            migrationBuilder.AddForeignKey(
                name: "fk_org_employee_position_type_id",
                table: "org_employee",
                column: "position_type_id",
                principalTable: "cmn_enum_record",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        private static string ForEachTenant(string body) => $$"""
            DO $$
            DECLARE tenants uuid[];
            DECLARE t uuid;
            BEGIN
                PERFORM set_config('app.tenant_enumeration', 'on', true);
                SELECT coalesce(array_agg(id), '{}') INTO tenants FROM tn_tenant;
                PERFORM set_config('app.tenant_enumeration', '', true);
                FOREACH t IN ARRAY tenants LOOP
                    PERFORM set_config('app.tenant_id', t::text, true);
                    {{body}}
                END LOOP;
                PERFORM set_config('app.tenant_id', '', true);
            END
            $$;
            """;
    }
}

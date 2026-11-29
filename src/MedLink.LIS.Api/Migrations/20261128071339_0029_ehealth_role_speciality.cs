using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0029_ehealth_role_speciality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cdn_speciality",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    parent_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    code = table.Column<string>(type: "text", nullable: true),
                    gender = table.Column<int>(type: "integer", nullable: false),
                    maturity = table.Column<int>(type: "integer", nullable: false),
                    for_telemedicine = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cdn_speciality", x => x.id);
                    table.ForeignKey(
                        name: "fk_cdn_speciality_parent_id",
                        column: x => x.parent_id,
                        principalTable: "cdn_speciality",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_dictionary",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    name = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    code = table.Column<string>(type: "text", nullable: true),
                    value = table.Column<string>(type: "text", nullable: true),
                    is_own = table.Column<bool>(type: "boolean", nullable: false),
                    hidden = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_dictionary", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ehd_employee",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    division_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    legal_entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    position_code = table.Column<string>(type: "text", nullable: true),
                    start_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    end_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    employee_type_code = table.Column<string>(type: "text", nullable: true),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ehealth_request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    party_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_status = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    is_fully_synced = table.Column<bool>(type: "boolean", nullable: false),
                    ehealth_updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    is_synced_with_ehealth = table.Column<bool>(type: "boolean", nullable: false),
                    ehealth_party_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_employee", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_employee_employee_id",
                        column: x => x.employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_health_care_service",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    licensed_unit_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    speciality_type_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    providing_condition_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_synced_with_ehealth = table.Column<bool>(type: "boolean", nullable: false),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    category_code = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    license_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    licensed_status = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_health_care_service", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sys_application_setting",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    name = table.Column<string>(type: "text", nullable: true),
                    type = table.Column<string>(type: "text", nullable: true),
                    type_name = table.Column<string>(type: "text", nullable: true),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    value = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sys_application_setting", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cdn_employee_speciality",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    speciality_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_main_speciality = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cdn_employee_speciality", x => x.id);
                    table.ForeignKey(
                        name: "fk_cdn_employee_speciality_employee_id",
                        column: x => x.employee_id,
                        principalTable: "org_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cdn_employee_speciality_speciality_id",
                        column: x => x.speciality_id,
                        principalTable: "cdn_speciality",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cdn_speciality_ehealth_evomis_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    evo_speciality_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ehealth_speciality_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cdn_speciality_ehealth_evomis_map", x => x.id);
                    table.ForeignKey(
                        name: "fk_cdn_speciality_ehealth_evomis_map_ehealth_speciality_id",
                        column: x => x.ehealth_speciality_id,
                        principalTable: "ehd_dictionary",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cdn_speciality_ehealth_evomis_map_evo_speciality_id",
                        column: x => x.evo_speciality_id,
                        principalTable: "cdn_speciality",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_speciality",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    speciality_code = table.Column<string>(type: "text", nullable: true),
                    speciality_officio = table.Column<bool>(type: "boolean", nullable: false),
                    level_code = table.Column<string>(type: "text", nullable: true),
                    qualification_type_code = table.Column<string>(type: "text", nullable: true),
                    attestation_name = table.Column<string>(type: "text", nullable: true),
                    attestation_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    valid_to_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    certificate_number = table.Column<string>(type: "text", nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_speciality", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_speciality_entity_id",
                        column: x => x.entity_id,
                        principalTable: "ehd_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_employee_health_care_service",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    employee_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    health_care_service_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    start_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    end_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_employee_health_care_service", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_employee_health_care_service_employee_id",
                        column: x => x.employee_id,
                        principalTable: "ehd_employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ehd_employee_health_care_service_health_care_service_id",
                        column: x => x.health_care_service_id,
                        principalTable: "ehd_health_care_service",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cdn_employee_speciality_employee_id",
                table: "cdn_employee_speciality",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_cdn_employee_speciality_speciality_id",
                table: "cdn_employee_speciality",
                column: "speciality_id");

            migrationBuilder.CreateIndex(
                name: "ix_cdn_speciality_parent_id",
                table: "cdn_speciality",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_cdn_speciality_ehealth_evomis_map_ehealth_speciality_id",
                table: "cdn_speciality_ehealth_evomis_map",
                column: "ehealth_speciality_id");

            migrationBuilder.CreateIndex(
                name: "ix_cdn_speciality_ehealth_evomis_map_evo_speciality_id",
                table: "cdn_speciality_ehealth_evomis_map",
                column: "evo_speciality_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_employee_id",
                table: "ehd_employee",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_health_care_service_employee_id",
                table: "ehd_employee_health_care_service",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_employee_health_care_service_health_care_service_id",
                table: "ehd_employee_health_care_service",
                column: "health_care_service_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_speciality_entity_id",
                table: "ehd_speciality",
                column: "entity_id");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE, DELETE ON cdn_speciality, ehd_dictionary, cdn_speciality_ehealth_evomis_map, sys_application_setting, ehd_employee, ehd_speciality, cdn_employee_speciality, ehd_health_care_service, ehd_employee_health_care_service TO lab_app;
                """);
            foreach (var table in new[] { "ehd_employee", "ehd_speciality", "ehd_health_care_service" })
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"""
                    CREATE POLICY {MigrationHelpers.PolicyName} ON {table}
                    USING (lis_tenant_guard() AND organization_id = lis_current_tenant()::text)
                    WITH CHECK (lis_tenant_guard() AND organization_id = lis_current_tenant()::text);
                    """);
            }
            migrationBuilder.Sql("""
                ALTER TABLE ehd_employee_health_care_service ENABLE ROW LEVEL SECURITY;
                ALTER TABLE ehd_employee_health_care_service FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON ehd_employee_health_care_service
                USING (lis_tenant_guard() AND EXISTS (
                    SELECT 1 FROM ehd_employee emp
                    WHERE emp.id = ehd_employee_health_care_service.employee_id
                      AND emp.organization_id = lis_current_tenant()::text))
                WITH CHECK (lis_tenant_guard() AND EXISTS (
                    SELECT 1 FROM ehd_employee emp
                    WHERE emp.id = ehd_employee_health_care_service.employee_id
                      AND emp.organization_id = lis_current_tenant()::text));
                """);
            migrationBuilder.Sql("""
                ALTER TABLE cdn_employee_speciality ENABLE ROW LEVEL SECURITY;
                ALTER TABLE cdn_employee_speciality FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON cdn_employee_speciality
                USING (lis_tenant_guard() AND EXISTS (
                    SELECT 1 FROM org_employee e
                    WHERE e.id = cdn_employee_speciality.employee_id
                      AND e.tenant_id = lis_current_tenant()))
                WITH CHECK (lis_tenant_guard() AND EXISTS (
                    SELECT 1 FROM org_employee e
                    WHERE e.id = cdn_employee_speciality.employee_id
                      AND e.tenant_id = lis_current_tenant()));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cdn_employee_speciality");

            migrationBuilder.DropTable(
                name: "cdn_speciality_ehealth_evomis_map");

            migrationBuilder.DropTable(
                name: "ehd_employee_health_care_service");

            migrationBuilder.DropTable(
                name: "ehd_speciality");

            migrationBuilder.DropTable(
                name: "sys_application_setting");

            migrationBuilder.DropTable(
                name: "ehd_dictionary");

            migrationBuilder.DropTable(
                name: "cdn_speciality");

            migrationBuilder.DropTable(
                name: "ehd_health_care_service");

            migrationBuilder.DropTable(
                name: "ehd_employee");
        }
    }
}

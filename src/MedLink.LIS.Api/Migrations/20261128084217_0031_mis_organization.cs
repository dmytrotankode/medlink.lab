using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0031_mis_organization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_org_employee_tenant_id",
                table: "org_employee");

            migrationBuilder.AddColumn<string>(
                name: "organization_id",
                table: "org_employee",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.Sql("UPDATE org_employee SET organization_id = tenant_id::text WHERE organization_id IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "organization_id",
                table: "org_employee",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "ehd_address",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    country_code = table.Column<string>(type: "text", nullable: true),
                    area = table.Column<string>(type: "text", nullable: true),
                    region = table.Column<string>(type: "text", nullable: true),
                    settlement = table.Column<string>(type: "text", nullable: true),
                    settlement_type_code = table.Column<string>(type: "text", nullable: true),
                    settlement_id = table.Column<string>(type: "text", nullable: true),
                    street_type_code = table.Column<string>(type: "text", nullable: true),
                    street = table.Column<string>(type: "text", nullable: true),
                    building = table.Column<string>(type: "text", nullable: true),
                    apartment = table.Column<string>(type: "text", nullable: true),
                    zip = table.Column<string>(type: "text", nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    region_id = table.Column<string>(type: "text", nullable: true),
                    area_id = table.Column<string>(type: "text", nullable: true),
                    street_id = table.Column<string>(type: "text", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_address", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ehd_phone",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_phone", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "org_organization",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    full_name = table.Column<string>(type: "text", nullable: true),
                    code = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    parent_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    category = table.Column<string>(type: "text", nullable: true),
                    allows_operating_without_ehealth = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_organization", x => x.id);
                    table.ForeignKey(
                        name: "fk_org_organization_parent_id",
                        column: x => x.parent_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_accreditation",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    category_code = table.Column<string>(type: "text", nullable: true),
                    issued_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    expiry_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    order_no = table.Column<string>(type: "text", nullable: true),
                    order_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_accreditation", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_accreditation_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_archive",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    place = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("pk_ehd_archive", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_archive_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_document",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    number = table.Column<string>(type: "text", nullable: true),
                    issued_by = table.Column<string>(type: "text", nullable: true),
                    issued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    issuing_country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_document", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_document_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_license",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    license_number = table.Column<string>(type: "text", nullable: true),
                    issued_by = table.Column<string>(type: "text", nullable: true),
                    issued_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    expiry_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    active_from_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    what_licensed = table.Column<string>(type: "text", nullable: true),
                    order_no = table.Column<string>(type: "text", nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_license", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_license_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_person",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    second_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    birth_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    gender_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    tax_id = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    email = table.Column<string>(type: "character varying(129)", maxLength: 129, nullable: true),
                    person_request_status = table.Column<int>(type: "integer", nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    discriminator = table.Column<string>(type: "text", nullable: true),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    position_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    no_tax_id = table.Column<bool>(type: "boolean", nullable: true),
                    email_verified = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_person", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_person_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_department",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    full_name = table.Column<string>(type: "text", nullable: true),
                    code = table.Column<string>(type: "text", nullable: true),
                    parent_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    zip_code = table.Column<string>(type: "text", nullable: true),
                    category = table.Column<string>(type: "text", nullable: true),
                    location = table.Column<string>(type: "text", nullable: true),
                    department_type_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_department", x => x.id);
                    table.ForeignKey(
                        name: "fk_org_department_department_type_id",
                        column: x => x.department_type_id,
                        principalTable: "cmn_enum_record",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_department_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_department_parent_id",
                        column: x => x.parent_id,
                        principalTable: "org_department",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_organization",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    edrpou = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    email = table.Column<string>(type: "text", nullable: true),
                    website = table.Column<string>(type: "text", nullable: true),
                    receiver_funds_code = table.Column<string>(type: "text", nullable: true),
                    beneficiary = table.Column<string>(type: "text", nullable: true),
                    security_redirect_uri = table.Column<string>(type: "text", nullable: true),
                    public_offer_consent_text = table.Column<string>(type: "text", nullable: true),
                    public_offer_consent = table.Column<bool>(type: "boolean", nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    owner_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    accreditation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    employee_request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    security_client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    is_updated_data_in_ehealth = table.Column<bool>(type: "boolean", nullable: false),
                    no_tax_id = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_organization", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_organization_accreditation_id",
                        column: x => x.accreditation_id,
                        principalTable: "ehd_accreditation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ehd_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ehd_organization_owner_id",
                        column: x => x.owner_id,
                        principalTable: "ehd_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ehd_division",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "text", nullable: true),
                    name = table.Column<string>(type: "text", nullable: true),
                    type_code = table.Column<string>(type: "text", nullable: true),
                    external_id = table.Column<string>(type: "text", nullable: true),
                    email = table.Column<string>(type: "text", nullable: true),
                    location_latitude = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    location_longitude = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ehealth_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    discriminator = table.Column<string>(type: "text", nullable: true),
                    department_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    legal_entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    organization_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_fully_synced = table.Column<bool>(type: "boolean", nullable: false),
                    is_synced_with_ehealth = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ehd_division", x => x.id);
                    table.ForeignKey(
                        name: "fk_ehd_division_department_id",
                        column: x => x.department_id,
                        principalTable: "org_department",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ehd_division_organization_id",
                        column: x => x.organization_id,
                        principalTable: "org_organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_org_employee_tenant_id_organization_id",
                table: "org_employee",
                columns: new[] { "tenant_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_ehd_accreditation_organization_id",
                table: "ehd_accreditation",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_archive_organization_id",
                table: "ehd_archive",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_division_department_id",
                table: "ehd_division",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_division_organization_id",
                table: "ehd_division",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_document_organization_id",
                table: "ehd_document",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_license_organization_id",
                table: "ehd_license",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_organization_accreditation_id",
                table: "ehd_organization",
                column: "accreditation_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_organization_organization_id",
                table: "ehd_organization",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_organization_owner_id",
                table: "ehd_organization",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_ehd_person_organization_id",
                table: "ehd_person",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_department_department_type_id",
                table: "org_department",
                column: "department_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_department_organization_id",
                table: "org_department",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_department_parent_id",
                table: "org_department",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_organization_parent_id",
                table: "org_organization",
                column: "parent_id");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE, DELETE ON org_organization, org_department, ehd_organization, ehd_division, ehd_person, ehd_address, ehd_phone, ehd_document, ehd_accreditation, ehd_license, ehd_archive TO lab_app;
                """);
            foreach (var table in new[] { "org_department", "ehd_organization", "ehd_division", "ehd_person", "ehd_document", "ehd_accreditation", "ehd_license", "ehd_archive" })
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
            migrationBuilder.DropTable(
                name: "ehd_address");

            migrationBuilder.DropTable(
                name: "ehd_archive");

            migrationBuilder.DropTable(
                name: "ehd_division");

            migrationBuilder.DropTable(
                name: "ehd_document");

            migrationBuilder.DropTable(
                name: "ehd_license");

            migrationBuilder.DropTable(
                name: "ehd_organization");

            migrationBuilder.DropTable(
                name: "ehd_phone");

            migrationBuilder.DropTable(
                name: "org_department");

            migrationBuilder.DropTable(
                name: "ehd_accreditation");

            migrationBuilder.DropTable(
                name: "ehd_person");

            migrationBuilder.DropTable(
                name: "org_organization");

            migrationBuilder.DropIndex(
                name: "ix_org_employee_tenant_id_organization_id",
                table: "org_employee");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "org_employee");

            migrationBuilder.CreateIndex(
                name: "ix_org_employee_tenant_id",
                table: "org_employee",
                column: "tenant_id");
        }
    }
}

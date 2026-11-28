using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0041_patient_app : Migration
    {
        private static readonly string[] TenantTables = { "lab_patient_app_link", "lab_patient_app_link_request" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_patient_app_link",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    integration_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    external_profile = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    matched_by = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false, defaultValue: "INN_BIRTHDATE"),
                    consent_confirmed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    consent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_patient_app_link", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_patient_app_link_request",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    integration_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    external_profile = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    reason = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false, defaultValue: "AMBIGUOUS"),
                    inn_masked = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    birth_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    candidate_patient_ids = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false, defaultValue: "[]"),
                    requested_patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    consent_confirmed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "PENDING"),
                    resolved_patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_patient_app_link_request", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_app_link_tenant_id_integration_id_external_profile",
                table: "lab_patient_app_link",
                columns: new[] { "tenant_id", "integration_id", "external_profile" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_app_link_tenant_id_patient_id",
                table: "lab_patient_app_link",
                columns: new[] { "tenant_id", "patient_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_patient_app_link_request_tenant_id_status",
                table: "lab_patient_app_link_request",
                columns: new[] { "tenant_id", "status" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_patient_app_link");

            migrationBuilder.DropTable(
                name: "lab_patient_app_link_request");
        }
    }
}

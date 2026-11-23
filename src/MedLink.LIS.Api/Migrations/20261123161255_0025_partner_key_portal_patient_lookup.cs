using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0025_partner_key_portal_patient_lookup : Migration
    {
        private const string PartnerTable = "lab_partner_access";
        private const string PartnerLookup = "key_hash = NULLIF(current_setting('app.partner_key_hash', true), '')";
        private const string PatientTable = "ord_patient";
        private const string PatientLookup = "id::text = NULLIF(current_setting('app.portal_patient_id', true), '')";

        private static readonly string[] Before = MigrationHelpers.BaseLookupSettings.Append("app.queue_access_code").ToArray();

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.ReplaceTenantGuard(migrationBuilder, Before.Append("app.partner_key_hash").Append("app.portal_patient_id"));
            MigrationHelpers.DisableRls(migrationBuilder, PartnerTable);
            MigrationHelpers.EnableRlsWithLookup(migrationBuilder, PartnerTable, PartnerLookup);
            MigrationHelpers.DisableRls(migrationBuilder, PatientTable);
            MigrationHelpers.EnableRlsWithLookup(migrationBuilder, PatientTable, PatientLookup);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.DisableRls(migrationBuilder, PatientTable);
            MigrationHelpers.EnableRls(migrationBuilder, PatientTable);
            MigrationHelpers.DisableRls(migrationBuilder, PartnerTable);
            MigrationHelpers.EnableRls(migrationBuilder, PartnerTable);
            MigrationHelpers.ReplaceTenantGuard(migrationBuilder, Before);
        }
    }
}

using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0024_queue_access_code_lookup : Migration
    {
        private const string Table = "lab_queue_ticket";
        private const string Lookup = "access_code = NULLIF(current_setting('app.queue_access_code', true), '')";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.ReplaceTenantGuard(migrationBuilder, MigrationHelpers.BaseLookupSettings.Append("app.queue_access_code"));
            MigrationHelpers.DisableRls(migrationBuilder, Table);
            MigrationHelpers.EnableRlsWithLookup(migrationBuilder, Table, Lookup);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            MigrationHelpers.DisableRls(migrationBuilder, Table);
            MigrationHelpers.EnableRls(migrationBuilder, Table);
            MigrationHelpers.ReplaceTenantGuard(migrationBuilder, MigrationHelpers.BaseLookupSettings);
        }
    }
}

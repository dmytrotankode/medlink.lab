using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0021_reference_dictionary_id_sequences : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("GRANT USAGE, SELECT ON SEQUENCE lab_unit_id_seq, lab_age_group_id_seq, lab_rejection_reason_id_seq, lab_cancel_reason_id_seq TO lab_app;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE USAGE, SELECT ON SEQUENCE lab_unit_id_seq, lab_age_group_id_seq, lab_rejection_reason_id_seq, lab_cancel_reason_id_seq FROM lab_app;");
        }
    }
}

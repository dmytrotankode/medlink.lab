using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0006_referral_ref_number : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "reg_number",
                table: "ehe_paper_medical_referral",
                newName: "ref_number");

            migrationBuilder.RenameColumn(
                name: "reg_number",
                table: "ehe_incoming_medical_referral",
                newName: "ref_number");

            migrationBuilder.RenameIndex(
                name: "ix_ehe_incoming_medical_referral_tenant_id_reg_number",
                table: "ehe_incoming_medical_referral",
                newName: "ix_ehe_incoming_medical_referral_tenant_id_ref_number");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ref_number",
                table: "ehe_paper_medical_referral",
                newName: "reg_number");

            migrationBuilder.RenameColumn(
                name: "ref_number",
                table: "ehe_incoming_medical_referral",
                newName: "reg_number");

            migrationBuilder.RenameIndex(
                name: "ix_ehe_incoming_medical_referral_tenant_id_ref_number",
                table: "ehe_incoming_medical_referral",
                newName: "ix_ehe_incoming_medical_referral_tenant_id_reg_number");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0007_clinic_settings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "accept_long_barcodes",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "clinic_profile",
                table: "lab_settings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "identification_scheme",
                table: "lab_settings",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "TUBE_UNIQUE");

            migrationBuilder.AddColumn<bool>(
                name: "lock_closed_orders",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_biobank",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "module_blood_group_journal",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "module_clinic_portal",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_doctor_portal",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_finance",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_microbiology",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "module_pathology_ext",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "module_preanalytics",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_qc",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "module_queue",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "module_reagents",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "preprinted_barcodes",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "require_doctor_verification",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "result_accept_window_days",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "accept_long_barcodes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "clinic_profile",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "identification_scheme",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "lock_closed_orders",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_biobank",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_blood_group_journal",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_clinic_portal",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_doctor_portal",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_finance",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_microbiology",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_pathology_ext",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_preanalytics",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_qc",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_queue",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "module_reagents",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "preprinted_barcodes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "require_doctor_verification",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "result_accept_window_days",
                table: "lab_settings");
        }
    }
}

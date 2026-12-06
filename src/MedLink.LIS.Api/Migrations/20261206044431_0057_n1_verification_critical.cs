using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0057_n1_verification_critical : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "precheck_at",
                table: "lab_test_result",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "precheck_status",
                table: "lab_test_result",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "verification_mode",
                table: "lab_test_result",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "autoverify_mode",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "PRECHECK");

            migrationBuilder.AddColumn<string>(
                name: "autoverify_suspend_reason",
                table: "lab_settings",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "autoverify_suspended",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "autoverify_suspended_at",
                table: "lab_settings",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "autoverify_suspended_by",
                table: "lab_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "critical_methods",
                table: "lab_settings",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "PHONE,IN_PERSON,MIS,LIS,OTHER");

            migrationBuilder.AddColumn<string>(
                name: "critical_notify_mode",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "AFTER_WITHIN_N");

            migrationBuilder.AddColumn<bool>(
                name: "critical_phone_required",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "critical_readback_required",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "critical_require_doctor_comment",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "verify_abnormal_in_group",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "CONFIRM");

            migrationBuilder.AddColumn<bool>(
                name: "verify_clean_orders_bulk",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "verify_manual_in_group",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "CONFIRM");

            migrationBuilder.AddColumn<string>(
                name: "verify_own_correction",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ALLOW_MARKED");

            migrationBuilder.AddColumn<string>(
                name: "verify_self_policy",
                table: "lab_settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ALLOW_MARKED");

            migrationBuilder.AddColumn<string>(
                name: "verification_mode",
                table: "lab_result_history",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "alert_id",
                table: "lab_panic_call",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_late",
                table: "lab_panic_call",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "method",
                table: "lab_panic_call",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "PHONE");

            migrationBuilder.AddColumn<string>(
                name: "recipient_employee_id",
                table: "lab_panic_call",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_role",
                table: "lab_panic_call",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "recorded_at",
                table: "lab_panic_call",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "notified_late",
                table: "lab_critical_alert",
                type: "boolean",
                nullable: false,
                defaultValue: false);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "precheck_at",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "precheck_status",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "verification_mode",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "autoverify_mode",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "autoverify_suspend_reason",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "autoverify_suspended",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "autoverify_suspended_at",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "autoverify_suspended_by",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_methods",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_notify_mode",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_phone_required",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_readback_required",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "critical_require_doctor_comment",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verify_abnormal_in_group",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verify_clean_orders_bulk",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verify_manual_in_group",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verify_own_correction",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verify_self_policy",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "verification_mode",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "alert_id",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "is_late",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "method",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "recipient_employee_id",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "recipient_role",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "recorded_at",
                table: "lab_panic_call");

            migrationBuilder.DropColumn(
                name: "notified_late",
                table: "lab_critical_alert");

        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0056_w0_result_audit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_lab_result_history_tenant_id",
                table: "lab_result_history");

            migrationBuilder.DropIndex(
                name: "ix_lab_result_attempt_tenant_id",
                table: "lab_result_attempt");

            migrationBuilder.DropIndex(
                name: "ix_lab_analyzer_message_tenant_id",
                table: "lab_analyzer_message");

            migrationBuilder.AddColumn<string>(
                name: "instrument_value",
                table: "lab_test_result",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_corrected",
                table: "lab_test_result",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "measured_at",
                table: "lab_result_history",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "raw_message_id",
                table: "lab_result_history",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason_code",
                table: "lab_result_history",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason_text",
                table: "lab_result_history",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "report_text",
                table: "lab_result_history",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "lab_result_history",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "analyzer_flags",
                table: "lab_result_attempt",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "measured_at",
                table: "lab_result_attempt",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "raw_message_id",
                table: "lab_result_attempt",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason_code",
                table: "lab_result_attempt",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason_text",
                table: "lab_result_attempt",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "report_text",
                table: "lab_result_attempt",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "message_key",
                table: "lab_analyzer_message",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_test_result_tenant_id_raw_message_id",
                table: "lab_test_result",
                columns: new[] { "tenant_id", "raw_message_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_history_tenant_id_raw_message_id",
                table: "lab_result_history",
                columns: new[] { "tenant_id", "raw_message_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attempt_tenant_id_raw_message_id",
                table: "lab_result_attempt",
                columns: new[] { "tenant_id", "raw_message_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_analyzer_message_tenant_id_analyzer_id_message_key",
                table: "lab_analyzer_message",
                columns: new[] { "tenant_id", "analyzer_id", "message_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_lab_test_result_tenant_id_raw_message_id",
                table: "lab_test_result");

            migrationBuilder.DropIndex(
                name: "ix_lab_result_history_tenant_id_raw_message_id",
                table: "lab_result_history");

            migrationBuilder.DropIndex(
                name: "ix_lab_result_attempt_tenant_id_raw_message_id",
                table: "lab_result_attempt");

            migrationBuilder.DropIndex(
                name: "ix_lab_analyzer_message_tenant_id_analyzer_id_message_key",
                table: "lab_analyzer_message");

            migrationBuilder.DropColumn(
                name: "instrument_value",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "is_corrected",
                table: "lab_test_result");

            migrationBuilder.DropColumn(
                name: "measured_at",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "raw_message_id",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "reason_code",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "reason_text",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "report_text",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "source",
                table: "lab_result_history");

            migrationBuilder.DropColumn(
                name: "analyzer_flags",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "measured_at",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "raw_message_id",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "reason_code",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "reason_text",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "report_text",
                table: "lab_result_attempt");

            migrationBuilder.DropColumn(
                name: "message_key",
                table: "lab_analyzer_message");

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_history_tenant_id",
                table: "lab_result_history",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_result_attempt_tenant_id",
                table: "lab_result_attempt",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_analyzer_message_tenant_id",
                table: "lab_analyzer_message",
                column: "tenant_id");
        }
    }
}

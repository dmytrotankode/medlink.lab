using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0033_organization_mis_base_url : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "mis_base_url",
                table: "org_organization",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            var id = MisBaseAddress.SettingId;
            migrationBuilder.Sql($"""
                INSERT INTO sys_application_setting (id, caption, name, type, type_name, is_enabled, value, created_on, created_by, modified_by, record_state)
                SELECT '{id}', '{MisBaseAddress.SettingCaption}', '{MisBaseAddress.SettingName}', 'System.String', 'System.String', TRUE, '{MisBaseAddress.DefaultValue}', TIMESTAMP '2026-11-28 00:00:00', '{MedLinkEnums.EmptyGuid}', '{MedLinkEnums.EmptyGuid}', {RecordStates.Active}
                WHERE NOT EXISTS (
                    SELECT 1 FROM sys_application_setting WHERE id = '{id}' OR name = '{MisBaseAddress.SettingName}'
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                DELETE FROM sys_application_setting
                WHERE id = '{MisBaseAddress.SettingId}' AND name = '{MisBaseAddress.SettingName}';
                """);

            migrationBuilder.DropColumn(
                name: "mis_base_url",
                table: "org_organization");
        }
    }
}

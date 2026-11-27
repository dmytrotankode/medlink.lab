using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0033_mis : Migration
    {
        private static readonly string[] TenantTables =
        [
            "lab_intervention_map_proposal",
            "lab_mis_referral_occurrence",
            "lab_mis_referral_schedule",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_intervention_map_proposal",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    intervention_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    intervention_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    intervention_name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_codes_json = table.Column<string>(type: "text", nullable: true),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    proposed_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    proposed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resolved_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    map_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_intervention_map_proposal", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_intervention_map_proposal_profile_id",
                        column: x => x.profile_id,
                        principalTable: "lab_test_profile",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_mis_referral_schedule",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    mis_referral_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    referral_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    package_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    request_json = table.Column<string>(type: "text", nullable: false),
                    first_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    interval_hours = table.Column<int>(type: "integer", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    department_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mis_referral_schedule", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_mis_referral_occurrence",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    schedule_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    no = table.Column<int>(type: "integer", nullable: false),
                    planned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    generated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mis_referral_occurrence", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_mis_referral_occurrence_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "lab_mis_referral_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_proposal_profile_id",
                table: "lab_intervention_map_proposal",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_proposal_tenant_id_status_intervention_code",
                table: "lab_intervention_map_proposal",
                columns: new[] { "tenant_id", "status", "intervention_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_referral_occurrence_schedule_id",
                table: "lab_mis_referral_occurrence",
                column: "schedule_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_referral_occurrence_tenant_id_schedule_id_no",
                table: "lab_mis_referral_occurrence",
                columns: new[] { "tenant_id", "schedule_id", "no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_referral_occurrence_tenant_id_status_planned_at",
                table: "lab_mis_referral_occurrence",
                columns: new[] { "tenant_id", "status", "planned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_referral_schedule_tenant_id_mis_referral_id",
                table: "lab_mis_referral_schedule",
                columns: new[] { "tenant_id", "mis_referral_id" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_intervention_map_proposal");

            migrationBuilder.DropTable(
                name: "lab_mis_referral_occurrence");

            migrationBuilder.DropTable(
                name: "lab_mis_referral_schedule");
        }
    }
}

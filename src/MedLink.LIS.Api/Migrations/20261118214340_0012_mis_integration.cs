using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0012_mis_integration : Migration
    {
        private static readonly string[] NewTables = { "lab_ehealth_intervention", "lab_intervention_map", "lab_intervention_map_test", "lab_analyzer_service", "lab_order_item", "lab_order_item_indicator", "lab_routing_log", "lab_mis_event_log", "lab_service_package" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "auto_reroute_offline",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "distribution_target_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<string>(
                name: "intervention_categories",
                table: "lab_settings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "laboratory_procedure");

            migrationBuilder.AddColumn<string>(
                name: "intervention_sync_cron",
                table: "lab_settings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "0 3 * * *");

            migrationBuilder.AddColumn<bool>(
                name: "require_distribution_confirmation",
                table: "lab_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "reroute_on_offline_minutes",
                table: "lab_settings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "routing_strategy",
                table: "lab_settings",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "PRIORITY_THEN_LOAD");

            migrationBuilder.AddColumn<DateTime>(
                name: "distributed_at",
                table: "lab_order_test",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "distributed_by_id",
                table: "lab_order_test",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "enqueued_on",
                table: "lab_order_test",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "order_item_id",
                table: "lab_order_test",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "routed_by",
                table: "lab_order_test",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "routing_status",
                table: "lab_order_test",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bed",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "distributed_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "distributed_by_id",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "distribution_status",
                table: "lab_order",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<string>(
                name: "mis_hospitalization_id",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mis_referral_id",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mis_referral_number",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "package_changed_by_doctor",
                table: "lab_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "package_code",
                table: "lab_order",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "package_name",
                table: "lab_order",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "planned_collection_at",
                table: "lab_order",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referral_context",
                table: "lab_order",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "requesting_department_name",
                table: "lab_order",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "room",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ward",
                table: "lab_order",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_enabled",
                table: "lab_analyzer_parameter_map",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "priority",
                table: "lab_analyzer_parameter_map",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "avg_tat_minutes",
                table: "lab_analyzer",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "lab_analyzer",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ANALYZER");

            migrationBuilder.AddColumn<string>(
                name: "location",
                table: "lab_analyzer",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "offline_since",
                table: "lab_analyzer",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "service_status",
                table: "lab_analyzer",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "ACTIVE");

            migrationBuilder.CreateTable(
                name: "lab_analyzer_service",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    avg_tat_minutes = table.Column<int>(type: "integer", nullable: false),
                    biomaterial_type_id = table.Column<int>(type: "integer", nullable: true),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_analyzer_service", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_analyzer_service_analyzer_id",
                        column: x => x.analyzer_id,
                        principalTable: "lab_analyzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_analyzer_service_profile_id",
                        column: x => x.profile_id,
                        principalTable: "lab_test_profile",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_ehealth_intervention",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code_system = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    service_group = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    source_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    synced_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_ehealth_intervention", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_mis_event_log",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    mis_referral_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    @event = table.Column<string>(name: "event", type: "character varying(64)", maxLength: 64, nullable: false),
                    payload = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    http_status = table.Column<int>(type: "integer", nullable: true),
                    locked_by = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    locked_until = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_mis_event_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_routing_log",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    @event = table.Column<string>(name: "event", type: "character varying(16)", maxLength: 16, nullable: false),
                    candidates_json = table.Column<string>(type: "text", nullable: true),
                    from_analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    analyzer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    rule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    routed_by = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    actor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_routing_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_service_package",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    context = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    purpose = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_cito = table.Column<bool>(type: "boolean", nullable: false),
                    items_json = table.Column<string>(type: "text", nullable: false),
                    source_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    synced_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_service_package", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_intervention_map",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    intervention_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    indicator_selection_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    min_selected = table.Column<int>(type: "integer", nullable: false),
                    readiness = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_pathology = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_intervention_map", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_intervention_map_intervention_id",
                        column: x => x.intervention_id,
                        principalTable: "lab_ehealth_intervention",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_intervention_map_profile_id",
                        column: x => x.profile_id,
                        principalTable: "lab_test_profile",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_order_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    intervention_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    intervention_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    intervention_name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    profile_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    selection_source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    selection_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ehealth_service_request_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    package_item_no = table.Column<int>(type: "integer", nullable: true),
                    is_cito = table.Column<bool>(type: "boolean", nullable: false),
                    comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_order_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_order_item_intervention_id",
                        column: x => x.intervention_id,
                        principalTable: "lab_ehealth_intervention",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_lab_order_item_order_id",
                        column: x => x.order_id,
                        principalTable: "lab_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_order_item_profile_id",
                        column: x => x.profile_id,
                        principalTable: "lab_test_profile",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lab_intervention_map_test",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    map_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_intervention_map_test", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_intervention_map_test_map_id",
                        column: x => x.map_id,
                        principalTable: "lab_intervention_map",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lab_intervention_map_test_test_id",
                        column: x => x.test_id,
                        principalTable: "lab_test_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lab_order_item_indicator",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    test_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    is_selected = table.Column<bool>(type: "boolean", nullable: false),
                    is_auto_added = table.Column<bool>(type: "boolean", nullable: false),
                    selected_by = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    selected_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    order_test_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    record_state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lab_order_item_indicator", x => x.id);
                    table.ForeignKey(
                        name: "fk_lab_order_item_indicator_item_id",
                        column: x => x.item_id,
                        principalTable: "lab_order_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_test_tenant_id_assigned_analyzer_id_status",
                table: "lab_order_test",
                columns: new[] { "tenant_id", "assigned_analyzer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_tenant_id_mis_referral_id",
                table: "lab_order",
                columns: new[] { "tenant_id", "mis_referral_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_analyzer_service_analyzer_id",
                table: "lab_analyzer_service",
                column: "analyzer_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_analyzer_service_profile_id",
                table: "lab_analyzer_service",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_analyzer_service_tenant_id_analyzer_id_profile_id",
                table: "lab_analyzer_service",
                columns: new[] { "tenant_id", "analyzer_id", "profile_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_ehealth_intervention_tenant_id_code",
                table: "lab_ehealth_intervention",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_intervention_id",
                table: "lab_intervention_map",
                column: "intervention_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_profile_id",
                table: "lab_intervention_map",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_tenant_id_intervention_id",
                table: "lab_intervention_map",
                columns: new[] { "tenant_id", "intervention_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_test_map_id",
                table: "lab_intervention_map_test",
                column: "map_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_test_tenant_id_map_id_test_id",
                table: "lab_intervention_map_test",
                columns: new[] { "tenant_id", "map_id", "test_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_intervention_map_test_test_id",
                table: "lab_intervention_map_test",
                column: "test_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_event_log_tenant_id_order_id_at",
                table: "lab_mis_event_log",
                columns: new[] { "tenant_id", "order_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_mis_event_log_tenant_id_status_next_attempt_at",
                table: "lab_mis_event_log",
                columns: new[] { "tenant_id", "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_intervention_id",
                table: "lab_order_item",
                column: "intervention_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_order_id",
                table: "lab_order_item",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_profile_id",
                table: "lab_order_item",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_tenant_id_intervention_id",
                table: "lab_order_item",
                columns: new[] { "tenant_id", "intervention_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_tenant_id_order_id",
                table: "lab_order_item",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_tenant_id_profile_id",
                table: "lab_order_item",
                columns: new[] { "tenant_id", "profile_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_indicator_item_id",
                table: "lab_order_item_indicator",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_item_indicator_tenant_id_item_id",
                table: "lab_order_item_indicator",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_routing_log_tenant_id_at",
                table: "lab_routing_log",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_routing_log_tenant_id_order_test_id",
                table: "lab_routing_log",
                columns: new[] { "tenant_id", "order_test_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_service_package_tenant_id_code",
                table: "lab_service_package",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            foreach (var table in NewTables)
            {
                MigrationHelpers.EnableRls(migrationBuilder, table);
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO lab_app;");
                migrationBuilder.Sql($"ALTER TABLE {table} OWNER TO lab_migrator;");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in NewTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_analyzer_service");

            migrationBuilder.DropTable(
                name: "lab_intervention_map_test");

            migrationBuilder.DropTable(
                name: "lab_mis_event_log");

            migrationBuilder.DropTable(
                name: "lab_order_item_indicator");

            migrationBuilder.DropTable(
                name: "lab_routing_log");

            migrationBuilder.DropTable(
                name: "lab_service_package");

            migrationBuilder.DropTable(
                name: "lab_intervention_map");

            migrationBuilder.DropTable(
                name: "lab_order_item");

            migrationBuilder.DropTable(
                name: "lab_ehealth_intervention");

            migrationBuilder.DropIndex(
                name: "ix_lab_order_test_tenant_id_assigned_analyzer_id_status",
                table: "lab_order_test");

            migrationBuilder.DropIndex(
                name: "ix_lab_order_tenant_id_mis_referral_id",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "auto_reroute_offline",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "distribution_target_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "intervention_categories",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "intervention_sync_cron",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "require_distribution_confirmation",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "reroute_on_offline_minutes",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "routing_strategy",
                table: "lab_settings");

            migrationBuilder.DropColumn(
                name: "distributed_at",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "distributed_by_id",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "enqueued_on",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "order_item_id",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "routed_by",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "routing_status",
                table: "lab_order_test");

            migrationBuilder.DropColumn(
                name: "bed",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "distributed_at",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "distributed_by_id",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "distribution_status",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "mis_hospitalization_id",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "mis_referral_id",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "mis_referral_number",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "package_changed_by_doctor",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "package_code",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "package_name",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "planned_collection_at",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "referral_context",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "requesting_department_name",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "room",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "ward",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "is_enabled",
                table: "lab_analyzer_parameter_map");

            migrationBuilder.DropColumn(
                name: "priority",
                table: "lab_analyzer_parameter_map");

            migrationBuilder.DropColumn(
                name: "avg_tat_minutes",
                table: "lab_analyzer");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "lab_analyzer");

            migrationBuilder.DropColumn(
                name: "location",
                table: "lab_analyzer");

            migrationBuilder.DropColumn(
                name: "offline_since",
                table: "lab_analyzer");

            migrationBuilder.DropColumn(
                name: "service_status",
                table: "lab_analyzer");
        }
    }
}

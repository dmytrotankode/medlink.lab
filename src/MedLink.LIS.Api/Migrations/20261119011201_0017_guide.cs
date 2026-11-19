using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0017_guide : Migration
    {
        private const string Schema = "guide";

        private static readonly string[] NewTables =
        {
            "gd_app", "gd_folder", "gd_set", "gd_set_item", "gd_anchor", "gd_scenario",
            "gd_scenario_variable", "gd_step", "gd_scenario_version", "gd_media", "gd_progress", "gd_anchor_report"
        };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: Schema);

            migrationBuilder.CreateTable(
                name: "gd_app", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    base_url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    default_locale = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false, defaultValue: "uk"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table => table.PrimaryKey("pk_gd_app", x => x.id));

            migrationBuilder.CreateTable(
                name: "gd_folder", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    icon = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_folder", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_folder_app_id",
                        column: x => x.app_id,
                        principalSchema: Schema,
                        principalTable: "gd_app",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                    table.ForeignKey(
                        name: "fk_gd_folder_parent_id",
                        column: x => x.parent_id,
                        principalSchema: Schema,
                        principalTable: "gd_folder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateTable(
                name: "gd_set", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    color = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    icon = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_set", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_set_app_id",
                        column: x => x.app_id,
                        principalSchema: Schema,
                        principalTable: "gd_app",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateTable(
                name: "gd_set_item", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    folder_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_set_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_set_item_set_id",
                        column: x => x.set_id,
                        principalSchema: Schema,
                        principalTable: "gd_set",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.CheckConstraint("ck_gd_set_item_one", "(scenario_id IS NULL) <> (folder_id IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "gd_anchor", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    route_pattern = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    strategies = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    fingerprint = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    parent_levels = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    screenshot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    health_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "unknown"),
                    health_checked_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    last_found_how = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_anchor", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_anchor_app_id",
                        column: x => x.app_id,
                        principalSchema: Schema,
                        principalTable: "gd_app",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateTable(
                name: "gd_scenario", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    folder_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    icon = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "draft"),
                    start_route = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    required_roles = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    required_module = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tags = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    est_minutes = table.Column<int>(type: "integer", nullable: true),
                    locale = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false, defaultValue: "uk"),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    draft_version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    published_version = table.Column<int>(type: "integer", nullable: true),
                    published_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_scenario", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_scenario_app_id",
                        column: x => x.app_id,
                        principalSchema: Schema,
                        principalTable: "gd_app",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                    table.ForeignKey(
                        name: "fk_gd_scenario_folder_id",
                        column: x => x.folder_id,
                        principalSchema: Schema,
                        principalTable: "gd_folder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateTable(
                name: "gd_scenario_variable", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    caption = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "fixed"),
                    default_value = table.Column<string>(type: "text", nullable: true),
                    options = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_scenario_variable", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_scenario_variable_scenario_id",
                        column: x => x.scenario_id,
                        principalSchema: Schema,
                        principalTable: "gd_scenario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gd_step", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anchor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    step_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "info"),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    body = table.Column<string>(type: "text", nullable: true),
                    route = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    highlight = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "element"),
                    parent_levels = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    rect = table.Column<string>(type: "jsonb", nullable: true),
                    padding = table.Column<int>(type: "integer", nullable: false, defaultValue: 6),
                    placement = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "auto"),
                    input_value = table.Column<string>(type: "text", nullable: true),
                    input_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "show"),
                    expect = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "next"),
                    wait_route = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    timeout_ms = table.Column<int>(type: "integer", nullable: false, defaultValue: 8000),
                    optional = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    block_outside = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    narration_media_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transcript = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_step", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_step_scenario_id",
                        column: x => x.scenario_id,
                        principalSchema: Schema,
                        principalTable: "gd_scenario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gd_step_anchor_id",
                        column: x => x.anchor_id,
                        principalSchema: Schema,
                        principalTable: "gd_anchor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gd_scenario_version", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: false),
                    published_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_scenario_version", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_scenario_version_scenario_id",
                        column: x => x.scenario_id,
                        principalSchema: Schema,
                        principalTable: "gd_scenario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gd_media", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    mime = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    size_bytes = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    transcript = table.Column<string>(type: "text", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: false),
                    modified_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    record_state = table.Column<int>(type: "integer", nullable: false, defaultValue: 2),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table => table.PrimaryKey("pk_gd_media", x => x.id));

            migrationBuilder.CreateTable(
                name: "gd_progress", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "started"),
                    last_step = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    started_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    completed_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "guided"),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_progress", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_progress_scenario_id",
                        column: x => x.scenario_id,
                        principalSchema: Schema,
                        principalTable: "gd_scenario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gd_anchor_report", schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    anchor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    step_id = table.Column<Guid>(type: "uuid", nullable: true),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    how = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    confidence = table.Column<decimal>(type: "numeric(4,3)", nullable: true),
                    route = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    new_strategies = table.Column<string>(type: "jsonb", nullable: true),
                    new_fingerprint = table.Column<string>(type: "jsonb", nullable: true),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reported_on = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    resolved = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gd_anchor_report", x => x.id);
                    table.ForeignKey(
                        name: "fk_gd_anchor_report_anchor_id",
                        column: x => x.anchor_id,
                        principalSchema: Schema,
                        principalTable: "gd_anchor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "ix_gd_app_tenant_id_code", schema: Schema, table: "gd_app", columns: new[] { "tenant_id", "code" }, unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.CreateIndex(name: "ix_gd_folder_tenant_id_app_id_parent_id_sort_order", schema: Schema, table: "gd_folder", columns: new[] { "tenant_id", "app_id", "parent_id", "sort_order" });
            migrationBuilder.CreateIndex(name: "ix_gd_folder_tenant_id_parent_id", schema: Schema, table: "gd_folder", columns: new[] { "tenant_id", "parent_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_set_tenant_id_app_id_sort_order", schema: Schema, table: "gd_set", columns: new[] { "tenant_id", "app_id", "sort_order" });
            migrationBuilder.CreateIndex(name: "ix_gd_set_tenant_id_app_id_code", schema: Schema, table: "gd_set", columns: new[] { "tenant_id", "app_id", "code" }, unique: true, filter: "record_state = 2 AND code IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.CreateIndex(name: "ix_gd_set_item_tenant_id_set_id_sort_order", schema: Schema, table: "gd_set_item", columns: new[] { "tenant_id", "set_id", "sort_order" });
            migrationBuilder.CreateIndex(name: "ix_gd_anchor_tenant_id_app_id_record_state", schema: Schema, table: "gd_anchor", columns: new[] { "tenant_id", "app_id", "record_state" });
            migrationBuilder.CreateIndex(name: "ix_gd_anchor_tenant_id_app_id_code", schema: Schema, table: "gd_anchor", columns: new[] { "tenant_id", "app_id", "code" }, unique: true, filter: "code IS NOT NULL AND record_state = 2")
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_tenant_id_app_id_folder_id_sort_order", schema: Schema, table: "gd_scenario", columns: new[] { "tenant_id", "app_id", "folder_id", "sort_order" });
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_tenant_id_app_id_status_record_state", schema: Schema, table: "gd_scenario", columns: new[] { "tenant_id", "app_id", "status", "record_state" });
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_tenant_id_folder_id", schema: Schema, table: "gd_scenario", columns: new[] { "tenant_id", "folder_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_variable_tenant_id_scenario_id", schema: Schema, table: "gd_scenario_variable", columns: new[] { "tenant_id", "scenario_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_variable_tenant_id_scenario_id_name", schema: Schema, table: "gd_scenario_variable", columns: new[] { "tenant_id", "scenario_id", "name" }, unique: true, filter: "record_state = 2")
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.CreateIndex(name: "ix_gd_step_tenant_id_scenario_id_sort_order", schema: Schema, table: "gd_step", columns: new[] { "tenant_id", "scenario_id", "sort_order" });
            migrationBuilder.CreateIndex(name: "ix_gd_step_tenant_id_anchor_id", schema: Schema, table: "gd_step", columns: new[] { "tenant_id", "anchor_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_scenario_version_tenant_id_scenario_id_version_no", schema: Schema, table: "gd_scenario_version", columns: new[] { "tenant_id", "scenario_id", "version_no" }, unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.CreateIndex(name: "ix_gd_media_tenant_id", schema: Schema, table: "gd_media", column: "tenant_id");
            migrationBuilder.CreateIndex(name: "ix_gd_progress_tenant_id_employee_id_scenario_id", schema: Schema, table: "gd_progress", columns: new[] { "tenant_id", "employee_id", "scenario_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_progress_tenant_id_scenario_id", schema: Schema, table: "gd_progress", columns: new[] { "tenant_id", "scenario_id" });
            migrationBuilder.CreateIndex(name: "ix_gd_anchor_report_tenant_id_anchor_id_resolved", schema: Schema, table: "gd_anchor_report", columns: new[] { "tenant_id", "anchor_id", "resolved" });

            migrationBuilder.Sql($"GRANT USAGE ON SCHEMA {Schema} TO lab_app;");
            migrationBuilder.Sql($"GRANT USAGE, CREATE ON SCHEMA {Schema} TO lab_migrator;");
            foreach (var table in NewTables)
            {
                MigrationHelpers.EnableRlsWithLookup(migrationBuilder, $"{Schema}.{table}", "tenant_id IS NULL");
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {Schema}.{table} TO lab_app;");
                migrationBuilder.Sql($"ALTER TABLE {Schema}.{table} OWNER TO lab_migrator;");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in NewTables)
                MigrationHelpers.DisableRls(migrationBuilder, $"{Schema}.{table}");

            migrationBuilder.Sql($"REVOKE USAGE, CREATE ON SCHEMA {Schema} FROM lab_migrator;");
            migrationBuilder.Sql($"REVOKE USAGE ON SCHEMA {Schema} FROM lab_app;");

            migrationBuilder.DropTable(name: "gd_anchor_report", schema: Schema);
            migrationBuilder.DropTable(name: "gd_progress", schema: Schema);
            migrationBuilder.DropTable(name: "gd_media", schema: Schema);
            migrationBuilder.DropTable(name: "gd_scenario_version", schema: Schema);
            migrationBuilder.DropTable(name: "gd_step", schema: Schema);
            migrationBuilder.DropTable(name: "gd_scenario_variable", schema: Schema);
            migrationBuilder.DropTable(name: "gd_scenario", schema: Schema);
            migrationBuilder.DropTable(name: "gd_anchor", schema: Schema);
            migrationBuilder.DropTable(name: "gd_set_item", schema: Schema);
            migrationBuilder.DropTable(name: "gd_set", schema: Schema);
            migrationBuilder.DropTable(name: "gd_folder", schema: Schema);
            migrationBuilder.DropTable(name: "gd_app", schema: Schema);

            migrationBuilder.DropSchema(name: Schema);
        }
    }
}

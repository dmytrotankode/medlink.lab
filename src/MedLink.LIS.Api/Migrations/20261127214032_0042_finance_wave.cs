using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Фінанси-хвиля (пакет 3.7): довідник знижок і промокодів, знижка замовлення; кредитний ліміт і ліміти програми платника; знижка й надлишок понад ліміт у замовленні.</summary>
    public partial class _0042_finance_wave : Migration
    {
        private static readonly string[] TenantTables = { "lab_discount", "lab_order_discount" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "annual_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "credit_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "credit_limit_mode",
                table: "lab_payer",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "WARN");

            migrationBuilder.AddColumn<decimal>(
                name: "visit_limit_amount",
                table: "lab_payer",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                table: "lab_order",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "limit_excess_amount",
                table: "lab_order",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "lab_discount",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    promo_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    valid_from = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    valid_to = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    max_uses = table.Column<int>(type: "integer", nullable: true),
                    used_count = table.Column<int>(type: "integer", nullable: false),
                    requires_document = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_lab_discount", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lab_order_discount",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    discount_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    fixed_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    document_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    granted_by_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    granted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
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
                    table.PrimaryKey("pk_lab_order_discount", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lab_discount_tenant_id_code",
                table: "lab_discount",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lab_discount_tenant_id_promo_code",
                table: "lab_discount",
                columns: new[] { "tenant_id", "promo_code" });

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_discount_tenant_id_order_id_is_active",
                table: "lab_order_discount",
                columns: new[] { "tenant_id", "order_id", "is_active" });

            foreach (var table in TenantTables)
                MigrationHelpers.EnableRls(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
                MigrationHelpers.DisableRls(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "lab_discount");

            migrationBuilder.DropTable(
                name: "lab_order_discount");

            migrationBuilder.DropColumn(
                name: "annual_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "credit_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "credit_limit_mode",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "visit_limit_amount",
                table: "lab_payer");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                table: "lab_order");

            migrationBuilder.DropColumn(
                name: "limit_excess_amount",
                table: "lab_order");
        }
    }
}

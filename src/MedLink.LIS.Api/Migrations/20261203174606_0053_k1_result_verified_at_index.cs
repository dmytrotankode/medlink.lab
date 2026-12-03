using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0053_k1_result_verified_at_index : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Функції політик RLS лише читають параметри сеансу (current_setting) — PARALLEL SAFE: інакше PostgreSQL не будує паралельних планів для жодного запиту під lab_app.
            migrationBuilder.Sql("ALTER FUNCTION lis_tenant_guard() PARALLEL SAFE; ALTER FUNCTION lis_current_tenant() PARALLEL SAFE;");

            migrationBuilder.CreateIndex(
                name: "ix_lab_test_result_tenant_id_verified_at",
                table: "lab_test_result",
                columns: new[] { "tenant_id", "verified_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER FUNCTION lis_tenant_guard() PARALLEL UNSAFE; ALTER FUNCTION lis_current_tenant() PARALLEL UNSAFE;");

            migrationBuilder.DropIndex(
                name: "ix_lab_test_result_tenant_id_verified_at",
                table: "lab_test_result");
        }
    }
}

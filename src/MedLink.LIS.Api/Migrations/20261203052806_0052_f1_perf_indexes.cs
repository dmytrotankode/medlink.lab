using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <inheritdoc />
    public partial class _0052_f1_perf_indexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Політики RLS: lis_tenant_guard()/lis_current_tenant() як (SELECT …) — один виклик на запит (InitPlan) замість plpgsql-виклику на кожен рядок.
            // На даних ХОКЛ (≈360 тис. тестів) це лишає запити тест↔результат ≈6 с → ≈1 с; сам предикат tenant_id = (SELECT …) дозволяє індекс за тенантом.
            migrationBuilder.Sql(PolicyRewrite("lis_tenant_guard()", "(SELECT lis_tenant_guard())", "lis_current_tenant()", "(SELECT lis_current_tenant())", "SELECT lis_tenant_guard()"));

            migrationBuilder.CreateIndex(
                name: "ix_lab_order_tenant_id_patient_id_order_datetime",
                table: "lab_order",
                columns: new[] { "tenant_id", "patient_id", "order_datetime" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PolicyRewrite("( SELECT lis_tenant_guard() AS lis_tenant_guard)", "lis_tenant_guard()", "( SELECT lis_current_tenant() AS lis_current_tenant)", "lis_current_tenant()", "~none~"));

            migrationBuilder.DropIndex(
                name: "ix_lab_order_tenant_id_patient_id_order_datetime",
                table: "lab_order");
        }

        /// <summary>Переписує USING/WITH CHECK усіх політик схеми public, що викликають функції тенанта; ідемпотентно (політики в новій формі пропускаються).</summary>
        private static string PolicyRewrite(string guardFrom, string guardTo, string tenantFrom, string tenantTo, string skipIfContains) => $$"""
            DO $$
            DECLARE r record; u text; w text;
            BEGIN
              FOR r IN SELECT schemaname, tablename, policyname, qual, with_check FROM pg_policies
                       WHERE schemaname = 'public'
                         AND (coalesce(qual, '') LIKE '%{{guardFrom}}%' OR coalesce(with_check, '') LIKE '%{{guardFrom}}%')
                         AND coalesce(qual, '') NOT LIKE '%{{skipIfContains}}%'
              LOOP
                u := replace(replace(r.qual, '{{guardFrom}}', '{{guardTo}}'), '{{tenantFrom}}', '{{tenantTo}}');
                w := replace(replace(r.with_check, '{{guardFrom}}', '{{guardTo}}'), '{{tenantFrom}}', '{{tenantTo}}');
                EXECUTE format('ALTER POLICY %I ON %I.%I%s%s', r.policyname, r.schemaname, r.tablename,
                               CASE WHEN u IS NULL THEN '' ELSE format(' USING (%s)', u) END,
                               CASE WHEN w IS NULL THEN '' ELSE format(' WITH CHECK (%s)', w) END);
              END LOOP;
            END $$;
            """;
    }
}

using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <summary>
    /// Глобальний адміністратор бачить, чи організація справді імпортована (активний підрозділ), одним набором
    /// запитів на весь список.
    ///
    /// Політика tenant_isolation лишається точно такою, як була: USING і WITH CHECK обмежені поточною
    /// організацією. Перелік додається ОКРЕМОЮ політикою лише для SELECT. PostgreSQL застосовує політики
    /// команді відповідного типу, тому SELECT бачить об'єднання (свої рядки плюс перелік), а DELETE, UPDATE
    /// та INSERT використовують лише tenant_isolation: чужий підрозділ не можна ні видалити, ні змінити,
    /// ні вставити. Це перевірено SQL-тестом у TenancyTests.
    /// </summary>
    public partial class _0035_organization_department_enumeration : Migration
    {
        private const string Table = "org_department";
        public const string SelectPolicyName = "org_department_enumeration_select";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // tenant_isolation не змінюється: перелік не повинен розширювати USING, бо USING керує DELETE.
            migrationBuilder.Sql($"DROP POLICY IF EXISTS {SelectPolicyName} ON {Table};");
            migrationBuilder.Sql($"""
                CREATE POLICY {SelectPolicyName} ON {Table} FOR SELECT
                USING (coalesce(current_setting('app.tenant_enumeration', true), '') = 'on');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"DROP POLICY IF EXISTS {SelectPolicyName} ON {Table};");
        }
    }
}

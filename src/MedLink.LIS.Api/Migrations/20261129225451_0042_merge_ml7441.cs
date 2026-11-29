using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    /// <summary>
    /// Злиття лінії feedback-tanko з ML-7441 (eab47dc). Схема з обох ліній уже створена їхніми міграціями;
    /// тут лише узгодження: у ML-7441 тіньову властивість Id прибрано з моделі IdMembershipDivision без міграції,
    /// тож колонка id у вже розгорнутих базах лишилася NOT NULL. Значення за замовчуванням дає змогу вставляти рядки
    /// без id. Команди ідемпотентні й не заважають, якщо колонку пізніше видалять окремою міграцією.
    /// </summary>
    public partial class _0042_merge_ml7441 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM information_schema.columns
                               WHERE table_schema = current_schema() AND table_name = 'id_membership_division' AND column_name = 'id') THEN
                        ALTER TABLE id_membership_division ALTER COLUMN id SET DEFAULT gen_random_uuid();
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM information_schema.columns
                               WHERE table_schema = current_schema() AND table_name = 'id_membership_division' AND column_name = 'id') THEN
                        ALTER TABLE id_membership_division ALTER COLUMN id DROP DEFAULT;
                    END IF;
                END $$;
                """);
        }
    }
}

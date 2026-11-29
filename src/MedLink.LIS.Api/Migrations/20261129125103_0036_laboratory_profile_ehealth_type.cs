using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    [DbContext(typeof(LisDbContext))]
    [Migration("20261129125103_0036_laboratory_profile_ehealth_type")]
    public partial class _0036_laboratory_profile_ehealth_type : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE sys_profile p
                SET type_id = type_row.id
                FROM sys_profile_role link
                JOIN sys_role role ON role.id = link.role_id AND role.record_state = 2
                JOIN (
                    VALUES
                        ('Адміністратор лабораторії','eHealth_Admin_Outpatient'),
                        ('Лікар-лаборант / завідувач КДЛ','eHealth_Specialist'),
                        ('Лікар-патологоанатом','eHealth_Specialist'),
                        ('Фельдшер-лаборант','eHealth_Assistant'),
                        ('Лаборант-гістолог','eHealth_Assistant'),
                        ('Медсестра пункту забору','eHealth_Assistant'),
                        ('Старша медсестра','eHealth_Assistant'),
                        ('Кур''єр','eHealth_Assistant'),
                        ('Кур''єр / логіст','eHealth_Assistant'),
                        ('Логіст','eHealth_Assistant'),
                        ('Реєстратор','eHealth_Receptionist_Outpatient'),
                        ('Реєстратор прийому патоморфології','eHealth_Receptionist_Outpatient'),
                        ('Фінансист','eHealth_HR_Outpatient')
                ) AS mapping(lab_caption, ehealth_code) ON mapping.lab_caption = role.caption
                JOIN LATERAL (
                    SELECT r.id FROM cmn_enum_record r
                    WHERE r.enum_type = 'EhealthRoles' AND r.code = mapping.ehealth_code AND r.record_state = 2
                    ORDER BY r.created_on
                    LIMIT 1
                ) type_row ON true
                WHERE link.profile_id = p.id
                  AND link.record_state = 2
                  AND p.type_id IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

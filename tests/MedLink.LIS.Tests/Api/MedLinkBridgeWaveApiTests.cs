// Етап 4: інтеграція з MedLink, вимкнена за замовчуванням. Міст до бази МІС лише для читання (MedLinkDirectory), проєкції працівника й
// пацієнта (MedLinkSyncService), IMisRecords (пацієнти й співробітники належать МІС → 409 MIS_OWNED), імпорт пацієнта при направленні,
// подія COLLECTED. Справжню МІС тести не чіпають: «МІС» — окрема схема mis_fake тієї самої тестової бази з порожніми таблицями структури МІС
// і роллю lab_app лише з SELECT. Рядків підключення й секретів немає.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.MedLinkBridge;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

/// <summary>Стенд із увімкненим мостом: підключення до схеми mis_fake (підроблена МІС) під роллю lab_app.</summary>
public sealed class MedLinkBridgeFactory : LisApiFactory
{
    public const string Schema = "mis_fake";
    public const string Doctor = "0a11ce00-0000-4000-8000-0000000000d1";
    public const string Technician = "0a11ce00-0000-4000-8000-0000000000d2";
    public const string Foreign = "0a11ce00-0000-4000-8000-0000000000d3";
    public const string ForeignOrganization = "0a11ce00-0000-4000-8000-000000000002";
    public const string Card = "0a11ce00-0000-4000-8000-0000000000c1";
    public const string OtherOrgCard = "0a11ce00-0000-4000-8000-0000000000c2";
    public const string ReferralCard = "0a11ce00-0000-4000-8000-0000000000c3";
    public const string OrderCard = "0a11ce00-0000-4000-8000-0000000000c4";
    public const string DoctorSub = "mis-fake-doctor-sub", TechnicianSub = "mis-fake-tech-sub", ForeignSub = "mis-fake-foreign-sub";

    private readonly object _seedLock = new();
    private bool _seeded;

    public MedLinkBridgeFactory()
    {
        using var c = new NpgsqlConnection(OwnerConnectionString);
        c.Open();
        using var cmd = new NpgsqlCommand($@"
            CREATE SCHEMA {Schema};
            CREATE TABLE {Schema}.org_organization (id uuid PRIMARY KEY, caption text, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.org_department (id uuid PRIMARY KEY, organization_id uuid, caption text, code text, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.cmn_person (id uuid PRIMARY KEY, user_id text, last_name varchar(100), name varchar(100), middle_name varchar(100), caption varchar(300), birthday timestamp, phone varchar(50), email varchar(129), ipn varchar(10), gender_id uuid, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.cmn_enum_record (id uuid PRIMARY KEY, enum_type text, code text, caption text, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.org_employee (id uuid PRIMARY KEY, person_id uuid, organization_id uuid, department_id uuid, caption text, is_locked boolean, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.sys_profile (id uuid PRIMARY KEY, caption text, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.sys_user_profile (id uuid PRIMARY KEY, user_id uuid, profile_id uuid, record_state int DEFAULT 2);
            CREATE TABLE {Schema}.mis_patient_card (id uuid PRIMARY KEY, person_id uuid, organization_id uuid, reg_number varchar(64), caption varchar(300), birthday timestamp, gender_id uuid, record_state int DEFAULT 2);
            GRANT USAGE ON SCHEMA {Schema} TO lab_app;
            GRANT SELECT ON ALL TABLES IN SCHEMA {Schema} TO lab_app;", c);
        cmd.ExecuteNonQuery();
    }

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:MedLink:Enabled"] = "true",
        ["Lab:MedLink:ConnectionString"] = AppConnectionString,
        ["Lab:MedLink:Schema"] = Schema,
        ["Lab:MedLink:DefaultLabRole"] = "LAB_DOCTOR",
        ["Lab:MedLink:ProfileRoles:Лаборант МІС"] = "LAB_TECHNICIAN"
    };

    /// <summary>Наповнює «МІС» даними організації стенда (id організації відомий лише після запуску сервера).</summary>
    public void EnsureMis()
    {
        lock (_seedLock)
        {
            if (_seeded) return;
            var org = TenantId;
            const string person = "'0a11ce00-0000-4000-8000-000000000a";
            using var c = new NpgsqlConnection(OwnerConnectionString);
            c.Open();
            using var cmd = new NpgsqlCommand($@"
                INSERT INTO {Schema}.cmn_enum_record (id, enum_type, code, caption) VALUES ('0a11ce00-0000-4000-8000-0000000000e9', 'Gender', 'F', 'Жінка');
                INSERT INTO {Schema}.org_organization (id, caption) VALUES ('{org}', 'Лікарня №1'), ('{ForeignOrganization}', 'Інша лікарня');
                INSERT INTO {Schema}.org_department (id, organization_id, caption, code) VALUES ('0a11ce00-0000-4000-8000-0000000000e1', '{org}', 'Лабораторне відділення МІС', 'LAB');
                INSERT INTO {Schema}.cmn_person (id, user_id, last_name, name, middle_name, caption, ipn, gender_id) VALUES
                  ({person}01', '{DoctorSub}', 'Мороз', 'Ірина', 'Петрівна', 'Мороз Ірина Петрівна', NULL, NULL),
                  ({person}02', '{TechnicianSub}', 'Лисенко', 'Анна', NULL, 'Лисенко Анна', NULL, NULL),
                  ({person}03', '{ForeignSub}', 'Чужий', 'Іван', NULL, 'Чужий Іван', NULL, NULL),
                  ({person}04', NULL, 'Ткаченко', 'Марія', 'Іванівна', 'Ткаченко Марія Іванівна', '1234567890', '0a11ce00-0000-4000-8000-0000000000e9'),
                  ({person}05', NULL, 'Бондаренко', 'Олена', NULL, 'Бондаренко Олена', NULL, NULL),
                  ({person}06', NULL, 'Шевчук', 'Петро', 'Олегович', 'Шевчук Петро Олегович', NULL, NULL),
                  ({person}07', NULL, 'Інша', 'Особа', NULL, 'Інша Особа', NULL, NULL);
                INSERT INTO {Schema}.org_employee (id, person_id, organization_id, department_id, caption) VALUES
                  ('{Doctor}', {person}01', '{org}', '0a11ce00-0000-4000-8000-0000000000e1', 'Мороз І. П.'),
                  ('{Technician}', {person}02', '{org}', NULL, 'Лисенко А.'),
                  ('{Foreign}', {person}03', '{ForeignOrganization}', NULL, 'Чужий І.');
                INSERT INTO {Schema}.sys_profile (id, caption) VALUES ('0a11ce00-0000-4000-8000-0000000000f1', 'Лаборант МІС');
                INSERT INTO {Schema}.sys_user_profile (id, user_id, profile_id) VALUES ('0a11ce00-0000-4000-8000-0000000000f2', '{Technician}', '0a11ce00-0000-4000-8000-0000000000f1');
                INSERT INTO {Schema}.mis_patient_card (id, person_id, organization_id, reg_number, caption, birthday) VALUES
                  ('{Card}', {person}04', '{org}', 'К-77', 'Ткаченко Марія Іванівна', '1980-03-15'),
                  ('{OtherOrgCard}', {person}07', '{ForeignOrganization}', 'К-88', 'Інша Особа', '1990-01-01'),
                  ('{ReferralCard}', {person}05', '{org}', 'К-91', 'Бондаренко Олена', '1991-05-05'),
                  ('{OrderCard}', {person}06', '{org}', 'К-92', 'Шевчук Петро Олегович', '1975-07-07');", c);
            cmd.ExecuteNonQuery();
            _seeded = true;
        }
    }

    /// <summary>Знімок усіх таблиць підробленої МІС: порівнюється до й після, щоб довести, що міст нічого не пише.</summary>
    public async Task<string> MisFingerprintAsync()
    {
        await using var c = new NpgsqlConnection(OwnerConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand($@"SELECT (SELECT count(*) FROM {Schema}.cmn_person) || '|' || (SELECT count(*) FROM {Schema}.mis_patient_card) || '|' || (SELECT count(*) FROM {Schema}.org_employee)
            || '|' || (SELECT count(*) FROM {Schema}.org_department) || '|' || (SELECT count(*) FROM {Schema}.sys_user_profile) || '|' || (SELECT md5(string_agg(t::text, '')) FROM {Schema}.cmn_person t)", c);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}

public class MedLinkBridgeWaveApiTests : IClassFixture<MedLinkBridgeFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly MedLinkBridgeFactory _f;
    public MedLinkBridgeWaveApiTests(MedLinkBridgeFactory f) { _f = f; f.EnsureMis(); }

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private async Task<T> InTenant<T>(Func<LisDbContext, Task<T>> action)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => action(db));
    }

    private async Task<HttpClient> LoginAsync(string sub)
    {
        var client = _f.AsIdentity(sub);
        var r = await client.PostAsync("/api/account/try-authenticate/", null);
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return client;
    }

    [Fact]
    public async Task Bridge_status_is_on_and_patient_card_is_found_and_imported_without_writing_to_the_mis()
    {
        var before = await _f.MisFingerprintAsync();
        var status = await Json(await Admin.GetAsync($"{Lab}/medlink/status"));
        Assert.True(status["enabled"]!.GetValue<bool>());
        Assert.Equal(_f.TenantId, S(status["organizationId"]));

        var found = await Json(await Admin.GetAsync($"{Lab}/medlink/patients?q=Ткаченко"));
        Assert.Equal(MedLinkBridgeFactory.Card, S(found[0]!["cardId"]));
        Assert.DoesNotContain(found.AsArray(), p => S(p!["cardId"]) == MedLinkBridgeFactory.OtherOrgCard); // картка чужої організації не видна
        await Problem(await Admin.GetAsync($"{Lab}/medlink/patients?q=Т"), HttpStatusCode.BadRequest);
        var departments = await Json(await Admin.GetAsync($"{Lab}/medlink/departments"));
        Assert.Contains(departments.AsArray(), d => S(d!["caption"]) == "Лабораторне відділення МІС");

        var imported = await Json(await Admin.PostAsync($"{Lab}/medlink/patients/{MedLinkBridgeFactory.Card}/import", null));
        Assert.Equal(MedLinkBridgeFactory.Card, S(imported["id"]));
        Assert.Equal("Ткаченко Марія Іванівна", S(imported["fullName"]));
        Assert.Equal("F", S(imported["gender"])); // стать у картці порожня: береться з особи
        Assert.Equal("1234567890", S((await Json(await Admin.GetAsync($"{Lab}/patients/{MedLinkBridgeFactory.Card}")))["taxId"]));
        await Json(await Admin.PostAsync($"{Lab}/medlink/patients/{MedLinkBridgeFactory.Card}/import", null)); // повторний імпорт оновлює, а не дублює
        Assert.Equal(1, await InTenant(db => db.Patients.CountAsync(p => p.Id == MedLinkBridgeFactory.Card)));

        await Problem(await Admin.PostAsync($"{Lab}/medlink/patients/{MedLinkBridgeFactory.OtherOrgCard}/import", null), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsync($"{Lab}/medlink/patients/0a11ce00-0000-4000-8000-0000000000ff/import", null), HttpStatusCode.NotFound);
        await Problem(await Admin.PostAsync($"{Lab}/medlink/patients/не-guid/import", null), HttpStatusCode.BadRequest);
        Assert.Equal(before, await _f.MisFingerprintAsync());
    }

    [Fact]
    public async Task Patients_and_employees_belong_to_the_mis_and_cannot_be_created_changed_or_deleted_in_the_lab()
    {
        var imported = await Json(await Admin.PostAsync($"{Lab}/medlink/patients/{MedLinkBridgeFactory.Card}/import", null));
        var id = S(imported["id"]);

        var create = await Problem(await Admin.PostAsJsonAsync($"{Lab}/patients", new { lastName = "Новенький", firstName = "Пацієнт", birthDate = "1990-01-01", gender = "M" }), HttpStatusCode.Conflict);
        Assert.Equal("MIS_OWNED", S(create["code"]));
        Assert.Equal("MIS_OWNED", S((await Problem(await Admin.PutAsJsonAsync($"{Lab}/patients/{id}", new { lastName = "Змінений", firstName = "Тест" }), HttpStatusCode.Conflict))["code"]));
        Assert.Equal("MIS_OWNED", S((await Problem(await Admin.DeleteAsync($"{Lab}/patients/{id}"), HttpStatusCode.Conflict))["code"]));
        Assert.Equal("MIS_OWNED", S((await Problem(await Admin.PostAsJsonAsync($"{Lab}/settings/users", new { fullName = "Новий Співробітник", labRoles = new[] { "LAB_TECHNICIAN" }, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode) }), HttpStatusCode.Conflict))["code"]));
        Assert.Equal("Ткаченко", S((await Json(await Admin.GetAsync($"{Lab}/patients/{id}")))["lastName"]));
    }

    [Fact]
    public async Task Order_for_a_mis_card_imports_the_patient_and_new_patient_in_the_order_is_refused()
    {
        var order = await Json(await Admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            patientId = MedLinkBridgeFactory.OrderCard, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), profileIds = Array.Empty<string>(), testIds = new[] { "GLU" }
        }));
        Assert.Equal(MedLinkBridgeFactory.OrderCard, S(order["patientId"]));
        Assert.Equal("Шевчук Петро Олегович", await InTenant(async db => (await db.Patients.AsNoTracking().SingleAsync(p => p.Id == MedLinkBridgeFactory.OrderCard)).Caption));

        var unknown = await Admin.PostAsJsonAsync($"{Lab}/orders", new { patientId = "0a11ce00-0000-4000-8000-0000000000fe", doctorId = DemoDataSeeder.Doctor, testIds = new[] { "GLU" } });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var refused = await Problem(await Admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            newPatient = new { lastName = "Новий", firstName = "У замовленні", birthDate = "1990-01-01", gender = "F" }, doctorId = DemoDataSeeder.Doctor, testIds = new[] { "GLU" }
        }), HttpStatusCode.Conflict);
        Assert.Equal("MIS_OWNED", S(refused["code"]));
    }

    [Fact]
    public async Task Referral_from_the_mis_imports_the_patient_and_collection_emits_the_collected_event_once()
    {
        Assert.Equal(0, await InTenant(db => db.Patients.CountAsync(p => p.Id == MedLinkBridgeFactory.ReferralCard)));
        var referral = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/mis/referrals", new
        {
            misReferralId = Guid.NewGuid().ToString(), referralNumber = "НП-S4-1", context = "INPATIENT", patientId = MedLinkBridgeFactory.ReferralCard, doctorId = DemoDataSeeder.Doctor,
            department = "Хірургія", ward = "3", bed = "2", items = new[] { new { interventionCode = "DEMO-LAB-CBC", indicators = new[] { "WBC", "RBC", "HGB", "HCT", "PLT" } } }
        }));
        Assert.Equal(1, await InTenant(db => db.Patients.CountAsync(p => p.Id == MedLinkBridgeFactory.ReferralCard)));
        var orderId = S(referral["orderId"]);
        Assert.Equal(0, await InTenant(db => db.MisEvents.CountAsync(e => e.OrderId == orderId && e.Event == MisEvents.Collected)));

        var barcode = await InTenant(db => db.Samples.Where(x => x.OrderId == orderId).Select(x => x.Barcode).FirstAsync());
        await Json(await Admin.PostAsync($"{Lab}/samples/{barcode}/collect", null));
        var events = await InTenant(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId && e.Event == MisEvents.Collected).ToListAsync());
        var collected = Assert.Single(events);
        Assert.Contains("collectedAt", collected.Payload);
    }

    [Fact]
    public async Task Mis_employee_becomes_a_lab_employee_with_the_mapped_role_on_login_and_foreign_organization_is_skipped()
    {
        var before = await _f.MisFingerprintAsync();
        var doctor = await LoginAsync(MedLinkBridgeFactory.DoctorSub);
        var me = await Json(await doctor.GetAsync($"{Lab}/context/me"));
        Assert.Equal(MedLinkBridgeFactory.Doctor, S(me["employee"]!["id"]));
        Assert.Equal("LAB_DOCTOR", S(me["employee"]!["labRoles"]![0])); // роль за замовчуванням
        Assert.Equal(_f.TenantId, S(me["organization"]!["id"]));
        Assert.Equal("Мороз Ірина Петрівна", S(me["employee"]!["fullName"]));
        Assert.Equal("0a11ce00-0000-4000-8000-0000000000e1", S(me["employee"]!["departmentId"]));

        var technician = await LoginAsync(MedLinkBridgeFactory.TechnicianSub);
        Assert.Equal("LAB_TECHNICIAN", S((await Json(await technician.GetAsync($"{Lab}/context/me")))["employee"]!["labRoles"]![0])); // профіль МІС → роль ЛІС
        await LoginAsync(MedLinkBridgeFactory.DoctorSub); // повторний вхід не дублює проєкцію
        Assert.Equal(1, await InTenant(db => db.Employees.CountAsync(e => e.Id == MedLinkBridgeFactory.Doctor)));

        var foreign = _f.AsIdentity(MedLinkBridgeFactory.ForeignSub);
        Assert.False((await foreign.PostAsync("/api/account/try-authenticate/", null)).IsSuccessStatusCode);
        Assert.Equal(before, await _f.MisFingerprintAsync());
    }
}

/// <summary>Усе вимкнено за замовчуванням: ЛІС автономна, міст нічого не робить, події COLLECTED немає.</summary>
[Collection("api")]
public class MedLinkBridgeDisabledByDefaultApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public MedLinkBridgeDisabledByDefaultApiTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Bridge_is_off_the_lab_creates_its_own_patients_and_no_collected_event_is_emitted()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var status = JsonNode.Parse(await (await admin.GetAsync($"{Lab}/medlink/status")).Content.ReadAsStringAsync())!;
        Assert.False(status["enabled"]!.GetValue<bool>());
        Assert.Equal("[]", await (await admin.GetAsync($"{Lab}/medlink/patients?q=Ткаченко")).Content.ReadAsStringAsync());
        Assert.Equal("[]", await (await admin.GetAsync($"{Lab}/medlink/departments")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"{Lab}/medlink/patients/{MedLinkBridgeFactory.Card}/import", null)).StatusCode);

        var patientId = await LabFlow.NewPatient(_f); // створення пацієнта працює, як і раніше
        var referral = JsonNode.Parse(await (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/mis/referrals", new
        {
            misReferralId = Guid.NewGuid().ToString(), referralNumber = "НП-S4-OFF", context = "INPATIENT", patientId, doctorId = DemoDataSeeder.Doctor,
            department = "Хірургія", ward = "3", bed = "2", items = new[] { new { interventionCode = "DEMO-LAB-CBC", indicators = new[] { "WBC", "RBC", "HGB", "HCT", "PLT" } } }
        })).Content.ReadAsStringAsync())!;
        var orderId = referral["orderId"]!.GetValue<string>();
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var barcode = await db.RunAsTenantAsync(_f.TenantId, () => db.Samples.Where(x => x.OrderId == orderId).Select(x => x.Barcode).FirstAsync());
        Assert.True((await admin.PostAsync($"{Lab}/samples/{barcode}/collect", null)).IsSuccessStatusCode);
        Assert.Equal(0, await db.RunAsTenantAsync(_f.TenantId, () => db.MisEvents.CountAsync(e => e.OrderId == orderId && e.Event == MisEvents.Collected)));
    }

    [Fact]
    public void Directory_without_flag_or_connection_is_disabled_and_refuses_to_read()
    {
        Assert.False(new MedLinkDirectory(new MedLinkOptions { Enabled = false, ConnectionString = "Host=nowhere" }).Enabled);
        Assert.False(new MedLinkDirectory(new MedLinkOptions { Enabled = true }).Enabled);
        Assert.Throws<InvalidOperationException>(() => new MedLinkDirectory(new MedLinkOptions { Schema = "x; DROP TABLE y" }));
        Assert.Equal("female", MedLinkDirectory.SexFrom(null, "Жінка"));
        Assert.Equal("male", MedLinkDirectory.SexFrom("M", null));
        Assert.Equal("unknown", MedLinkDirectory.SexFrom(null, "Невідомий"));
    }
}

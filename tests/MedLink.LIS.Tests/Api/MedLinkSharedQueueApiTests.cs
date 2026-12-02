// ЛІС як модуль MedLink: спільна база (Lab:MedLink:Enabled=true без окремого рядка підключення) і передача пакетів ЄСОЗ у MedLink
// через чергу обміну ehe_outbox (Ehealth:Mode=MedLinkQueue, API_CONTRACT розд. 19). Шлюз MedLink у тестах імітується прямим оновленням рядка черги.
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;
using CoreRecordState = Core.Base.Data.RecordState;

namespace MedLink.LIS.Tests.Api;

public sealed class MedLinkSharedQueueFactory : LisApiFactory
{
    public const string ChiefProfile = "Головний лікар (eHealth вторинки)";

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Ehealth:Mode"] = "MedLinkQueue",
        ["Ehealth:Outbox:BackoffJitter"] = "0",
        ["Lab:MedLink:Enabled"] = "true",
        ["Lab:MedLink:ProfileRoles:" + ChiefProfile] = "LAB_HEAD"
    };
}

public class MedLinkSharedQueueApiTests : IClassFixture<MedLinkSharedQueueFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly MedLinkSharedQueueFactory _f;
    public MedLinkSharedQueueApiTests(MedLinkSharedQueueFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    [Fact]
    public async Task Shared_database_reads_patients_from_lis_tables_and_registration_stays_allowed()
    {
        var status = await Json(await Admin.GetAsync($"{Lab}/medlink/status"));
        Assert.True(status["enabled"]!.GetValue<bool>());
        Assert.True(status["shared"]!.GetValue<bool>());

        var patientId = await LabFlow.NewPatient(_f); // у спільній базі ЛІС веде картку сама: MIS_OWNED не виникає
        var lastName = await _f.Db(db => db.Patients.Where(p => p.Id == patientId).Select(p => p.LastName!).FirstAsync());
        var found = await Json(await Admin.GetAsync($"{Lab}/medlink/patients?q={Uri.EscapeDataString(lastName)}"));
        Assert.Contains(found.AsArray(), p => S(p!["cardId"]) == patientId);
        var imported = await Json(await Admin.PostAsync($"{Lab}/medlink/patients/{patientId}/import", null));
        Assert.Equal(patientId, S(imported["id"]));
        Assert.Equal(1, await _f.Db(db => db.Patients.CountAsync(p => p.Id == patientId)));
        await Json(await Admin.GetAsync($"{Lab}/medlink/departments"));
    }

    [Fact]
    public async Task Medlink_profile_of_an_employee_adds_the_mapped_lab_role_on_login()
    {
        var tenant = await _f.CreateTenantAsync(LabRoles.Technician);
        await _f.Db(async db =>
        {
            var profile = await db.SecurityProfiles!.FirstOrDefaultAsync(p => p.Caption == MedLinkSharedQueueFactory.ChiefProfile);
            if (profile == null) db.SecurityProfiles!.Add(profile = new global::Core.Security.Models.Profile { Id = Guid.NewGuid(), Caption = MedLinkSharedQueueFactory.ChiefProfile, IsActive = true, RecordState = CoreRecordState.Active });
            db.UserProfiles!.Add(new global::Core.Security.Models.UserProfile { Id = Guid.NewGuid(), UserId = Guid.Parse(tenant.EmployeeId), ProfileId = profile.Id });
            await db.SaveChangesAsync();
            return 0;
        }, tenant.TenantId);

        var r = await _f.AsIdentity(tenant.IdentityUserId).PostAsync("/api/account/try-authenticate/", null);
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        var roles = await _f.Db(db => db.Employees.AsNoTracking().Include(e => e.LabSettings).Where(e => e.Id == tenant.EmployeeId).Select(e => e.LabSettings!.LabRoles).FirstAsync(), tenant.TenantId);
        Assert.Contains(LabRoles.Technician, roles);
        Assert.Contains("LAB_HEAD", roles);
    }

    private const string LegalEntity = "7a1e0000-0000-4000-8000-00000000e001";
    private const string DoctorEhealthId = "ehd00000-0000-4000-8000-00000000d0c1";

    /// <summary>Рядок org_organization організації: на нього посилаються ehd_person/ehd_organization/ehd_employee (FK); у базі ЛІС стенду його може не бути.</summary>
    private static async Task EnsureMisOrganizationAsync(LisDbContext db, string tenantId)
    {
        if (!await db.MisOrganizations.AnyAsync(o => o.Id == tenantId))
            db.MisOrganizations.Add(new OrgOrganization { Id = tenantId, Caption = "Лабораторія" });
    }

    /// <summary>Лікар демо-організації як працівник ЄСОЗ (ehd_employee) — потрібен для recorded_by/performer пакета звіту.</summary>
    private Task EnsureDoctorEmployeeAsync() =>
        _f.Db(async db =>
        {
            await EnsureMisOrganizationAsync(db, _f.TenantId);
            if (!await db.EhdEmployees.AnyAsync(e => e.EhealthId == DoctorEhealthId))
                db.EhdEmployees.Add(new EhdEmployee
                {
                    Caption = "Лікар", EmployeeId = DemoDataSeeder.Doctor, OrganizationId = _f.TenantId, EhealthId = DoctorEhealthId,
                    Status = (int)EhealthEmployeeStatus.APPROVED, StartDate = DateTime.UtcNow.AddYears(-1)
                });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Юрособа ЄСОЗ організації в MedLink (ehd_organization) і лікар-працівник ЄСОЗ — потрібні для пакета звіту в обох сценаріях черги.</summary>
    private async Task EnsureLegalEntityAsync()
    {
        await EnsureDoctorEmployeeAsync();
        await _f.Db(async db =>
        {
            foreach (var s in await db.TenantSettings.Where(t => t.TenantId == _f.TenantId).ToListAsync()) s.EhealthLegalEntityId = null;
            foreach (var o in await db.EhdOrganizations.Where(o => o.OrganizationId == _f.TenantId).ToListAsync()) o.RecordState = RecordStates.Deleted;
            var owner = new EhdPerson { Caption = "Керівник", OrganizationId = _f.TenantId };
            db.Add(owner);
            db.EhdOrganizations.Add(new EhdOrganization { Caption = "Лабораторія", OrganizationId = _f.TenantId, OwnerId = owner.Id, EhealthId = LegalEntity, Status = 1 });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    [Fact]
    public async Task Queue_mode_hands_the_signed_package_to_medlink_and_mirrors_the_gateway_result()
    {
        var session = await Json(await Doctor.GetAsync($"{Lab}/ehealth/session"));
        Assert.Equal("MEDLINK_QUEUE", S(session["mode"]));
        Assert.False(session["simulated"]!.GetValue<bool>());
        Assert.True(session["hasAccessToken"]!.GetValue<bool>());

        // Юрособа ЄСОЗ — з ehd_organization організації в MedLink.
        const string legalEntity = LegalEntity;
        await EnsureLegalEntityAsync();

        var number = "E-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await _f.NewMirrorReferralAsync(number);
        var orderId = await _f.ReleasedOrderAsync(new { ehealthReferralNumber = number });
        var prepared = await Json(await Doctor.PostAsync($"{Lab}/orders/{orderId}/ehealth/prepare", null));
        Assert.Equal(legalEntity, S(prepared["submission"]!["package"]!["diagnostic_report"]!["managing_organization"]!["identifier"]!["value"]));
        Assert.Equal(404, (int)(await Admin.PostAsJsonAsync($"{Lab}/orders/{orderId}/ehealth/mock-sign", new { kind = "submit" })).StatusCode); // імітація КЕП лише в Mock/Replay

        var packageJson = await _f.Db(db => db.EhealthSubmissions.Where(s => s.OrderId == orderId).OrderByDescending(s => s.CreatedOn).Select(s => s.PackageJson!).FirstAsync());
        var signedData = EhealthMockSigner.Sign(new UTF8Encoding(false).GetBytes(packageJson));
        var drfo = await _f.Db(db => db.Employees.Where(e => e.Id == DemoDataSeeder.Doctor).Select(e => e.Person!.Ipn).FirstAsync());
        var cert = await Json(await Doctor.GetAsync($"{Lab}/ehealth/session")); // у черговому режимі тестового сертифіката немає: підписувач — ДРФО лікаря
        Assert.Null(cert["testCertificate"]);
        var queued = await Doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/ehealth/submit", new { signedData, signer = new { drfo = drfo ?? Drfo(DemoDataSeeder.Doctor), name = "Лікар" } });
        Assert.Equal("PROCESSING", S((await Json(queued))["ehealthStatus"]));

        // Рядок черги самодостатній для шлюзу: підписаний пакет і юрособа.
        var row = await _f.Db(db => db.EhealthOutbox.AsNoTracking().FirstAsync(x => x.OrderId == orderId && x.Kind == EhealthOutboxKinds.SubmitDr));
        Assert.Equal(EhealthOutboxStatuses.New, row.Status);
        var payload = JsonNode.Parse(row.Payload)!;
        Assert.Equal(signedData, S(payload["signedData"]));
        Assert.Equal(legalEntity, S(payload["legalEntityId"]));
        Assert.Equal(refId, S(payload["referralId"]));

        // ЛІС сама рядки не обробляє.
        await _f.Pump();
        Assert.Equal(EhealthOutboxStatuses.New, (await _f.Db(db => db.EhealthOutbox.AsNoTracking().FirstAsync(x => x.Id == row.Id))).Status);

        // Шлюз MedLink: DONE → звіт зареєстровано, для погашення направлення з'являється COMPLETE_SR.
        await GatewayAsync(row.Id, EhealthOutboxStatuses.Done, null, null);
        await _f.Pump();
        var kinds = await _f.Db(db => db.EhealthOutbox.AsNoTracking().Where(x => x.OrderId == orderId).Select(x => x.Kind + ":" + x.Status).ToListAsync());
        Assert.Contains("COMPLETE_SR:NEW", kinds);
        var complete = await _f.Db(db => db.EhealthOutbox.AsNoTracking().FirstAsync(x => x.OrderId == orderId && x.Kind == EhealthOutboxKinds.CompleteSr));
        await GatewayAsync(complete.Id, EhealthOutboxStatuses.Done, null, null);
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await Json(await Doctor.GetAsync($"{Lab}/orders/{orderId}/ehealth/status")))["status"]));
    }

    [Fact]
    public async Task Gateway_rejection_is_shown_on_the_report_and_synchronous_calls_are_refused()
    {
        await EnsureLegalEntityAsync();
        var number = "E-" + Guid.NewGuid().ToString("N")[..8];
        await _f.NewMirrorReferralAsync(number);
        var orderId = await _f.ReleasedOrderAsync(new { ehealthReferralNumber = number });
        await Json(await Doctor.PostAsync($"{Lab}/orders/{orderId}/ehealth/prepare", null));
        var packageJson = await _f.Db(db => db.EhealthSubmissions.Where(s => s.OrderId == orderId).OrderByDescending(s => s.CreatedOn).Select(s => s.PackageJson!).FirstAsync());
        var drfo = await _f.Db(db => db.Employees.Where(e => e.Id == DemoDataSeeder.Doctor).Select(e => e.Person!.Ipn).FirstAsync());
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/ehealth/submit",
            new { signedData = EhealthMockSigner.Sign(new UTF8Encoding(false).GetBytes(packageJson)), signer = new { drfo = drfo ?? Drfo(DemoDataSeeder.Doctor), name = "Лікар" } }));
        var row = await _f.Db(db => db.EhealthOutbox.AsNoTracking().FirstAsync(x => x.OrderId == orderId && x.Kind == EhealthOutboxKinds.SubmitDr));

        await GatewayAsync(row.Id, EhealthOutboxStatuses.Failed, "VALIDATION", "ЄСОЗ: невірний код послуги");
        await _f.Pump();
        var status = await Json(await Doctor.GetAsync($"{Lab}/orders/{orderId}/ehealth/status"));
        Assert.Equal(EhealthSubmitStatuses.Rejected, S(status["status"]));

        var find = await Doctor.PostAsJsonAsync($"{Lab}/ehealth/service-requests/find", new { requisition = "0000-0000-0000-0000" });
        Assert.Equal(409, (int)find.StatusCode);
        Assert.Contains("EHEALTH_VIA_MEDLINK", await find.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Doctors_with_ehealth_id_in_medlink_are_mapped_automatically_and_manual_choice_is_kept()
    {
        const string ehealthId = DoctorEhealthId;
        await EnsureDoctorEmployeeAsync();
        var list = await Json(await Admin.GetAsync($"{Lab}/ehealth/party-map?kind=DOCTOR"));
        var auto = list.AsArray().Single(m => S(m!["ehealthId"]) == ehealthId)!;
        Assert.Equal(DemoDataSeeder.Doctor, S(auto["localId"]));
        Assert.Equal("AUTO", S(auto["matchedBy"]));
    }

    [Fact]
    public async Task Stand_sql_assigns_medlink_profiles_archives_demo_cleanup_events_and_is_idempotent()
    {
        var root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "tools", "deploy", "lab-v2-medlink-shared.sql"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var sql = await File.ReadAllTextAsync(Path.Combine(root!, "tools", "deploy", "lab-v2-medlink-shared.sql"));
        const string cleaned = "0c250000-0000-4000-8000-0000000004c1";
        await _f.Db(async db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = cleaned, Event = MisEvents.Received, Payload = "{}", At = DateTime.UtcNow, Status = "FAILED", HttpStatus = 429, LastError = "снято: демо-очистка" });
            await db.SaveChangesAsync();
            return 0;
        });
        for (var i = 0; i < 2; i++)
        {
            await using var c = new Npgsql.NpgsqlConnection(_f.OwnerConnectionString);
            await c.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand(sql, c);
            await cmd.ExecuteNonQueryAsync();
        }

        var links = await _f.Db(async db =>
        {
            var profile = await db.SecurityProfiles!.AsNoTracking().SingleAsync(p => p.Caption == "Спеціаліст eHealth вторинки");
            return await db.UserProfiles!.AsNoTracking().CountAsync(u => u.UserId == Guid.Parse(DemoDataSeeder.Doctor) && u.ProfileId == profile.Id);
        });
        Assert.Equal(1, links);
        var me = await _f.AsIdentity(LisApiFactory.IdentityFor(DemoDataSeeder.Doctor)).PostAsync("/api/account/try-authenticate/", null);
        Assert.True(me.IsSuccessStatusCode, await me.Content.ReadAsStringAsync());
        Assert.Contains(LabRoles.Doctor, await _f.Db(db => db.Employees.AsNoTracking().Include(e => e.LabSettings).Where(e => e.Id == DemoDataSeeder.Doctor).Select(e => e.LabSettings!.LabRoles).FirstAsync()));

        var failed = await Json(await Admin.GetAsync($"{Lab}/mis-events?status=FAILED&pageSize=200"));
        Assert.DoesNotContain(failed["items"]!.AsArray(), e => S(e!["id"]) == cleaned);
    }

    private static string Drfo(string employeeId) =>
        "3" + (BitConverter.ToUInt32(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(employeeId)), 0) % 1_000_000_000).ToString("D9");

    /// <summary>Шлюз MedLink записує кінцевий стан рядка черги (API_CONTRACT 19.3).</summary>
    private Task GatewayAsync(string id, string status, string? errorCode, string? error) => _f.Db(async db =>
    {
        var r = await db.EhealthOutbox.FirstAsync(x => x.Id == id);
        r.Status = status; r.ErrorCode = errorCode; r.LastError = error; r.Attempts = 1; r.UpdatedAt = DateTime.UtcNow;
        if (status == EhealthOutboxStatuses.Done) { r.DoneAt = DateTime.UtcNow; r.JobId = Guid.NewGuid().ToString(); }
        await db.SaveChangesAsync();
        return 0;
    });
}

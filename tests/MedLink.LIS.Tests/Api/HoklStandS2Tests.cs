// S2: дані стенду ХОКЛ для сцен, що після S1 лишались порожніми або падали: направлення МІС з пульта показу з кодами каталогу організації,
// архів зразків і акти утилізації, схожа картка пацієнта, газоаналізатор без зв'язку з чергою, перевірена відновленням резервна копія,
// персонал патоморфології.
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RecordStates = MedLink.LIS.Api.Data.Entities.RecordStates;

namespace MedLink.LIS.Tests.Api;

[Collection("hokl")]
public class HoklStandS2Tests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklStandS2Tests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static JsonNode ToNode(object o) => JsonNode.Parse(JsonSerializer.Serialize(o, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;

    private async Task<JsonNode> PrepareAsync() => await Json(await (await _f.HoklAsync("admin")).PostAsync($"{Base}/stand-console/prepare", null));

    // ------------------------------------------------------------------ 1. направлення МІС з пульта показу

    [Fact]
    public async Task Stand_mis_referral_uses_the_intervention_codes_of_the_tenant_catalog_and_arrives_as_a_cito_icu_referral()
    {
        // як на стенді: словник вимкнений нічною синхронізацією, кодів DEMO-LAB-* в організації немає
        await _f.InHoklAsync((_, db) => db.Interventions.ExecuteUpdateAsync(s => s.SetProperty(i => i.IsActive, false)));
        Assert.False(await _f.InHoklAsync((_, db) => db.Interventions.AnyAsync(i => i.Code.StartsWith("DEMO-"))));
        var expected = await _f.InHoklAsync((_, db) => db.InterventionMaps.AsNoTracking().Where(m => m.IsActive && m.Profile != null && StandConsoleService.CitoPanel.Select(p => p.Profile).Contains(m.Profile.Code))
            .Select(m => m.Intervention!.Code).ToListAsync());
        Assert.NotEmpty(expected);

        var admin = await _f.HoklAsync("admin");
        var r = await Json(await admin.PostAsJsonAsync($"{Base}/stand-console/events/mis-referral", new { }));
        Assert.Equal("mis", r["source"]!.GetValue<string>());
        var number = r["referralNumber"]!.GetValue<string>();

        var order = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Include(o => o.Items).Where(o => o.MisReferralNumber == number)
            .Select(o => new { o.Id, o.IsUrgentCito, o.MisReferralId, o.RequestingDepartmentName, o.ReferrerDoctorName, Codes = o.Items.Select(i => i.InterventionCode).ToList(), Statuses = o.Items.Select(i => i.Status).ToList() })
            .SingleAsync());
        Assert.True(order.IsUrgentCito);
        Assert.NotNull(order.MisReferralId);
        Assert.Equal(expected.OrderBy(c => c), order.Codes.OrderBy(c => c));
        Assert.DoesNotContain("UNMAPPED", order.Statuses);
        Assert.Equal("ВАІТ хірургічна", order.RequestingDepartmentName);
        Assert.DoesNotContain("DEMO", order.ReferrerDoctorName ?? "");
        // події для МІС (прийом, далі етапи й результати) ставляться в чергу доставки
        Assert.True(await _f.InHoklAsync((_, db) => db.MisEvents.AsNoTracking().AnyAsync(e => e.OrderId == order.Id && e.Event == MisEvents.Received)));
    }

    // ------------------------------------------------------------------ 2. архів зразків і акти утилізації

    [Fact]
    public async Task Prepare_fills_the_sample_archive_with_signed_and_pending_disposal_acts_and_a_due_list()
    {
        // історія стенду — 90 днів; тестова історія коротша, тож частина прийнятих пробірок «старіє» на два тижні
        await _f.InHoklAsync(async (_, db) =>
        {
            var bio = await db.BiomaterialTypes.AsNoTracking().Where(b => b.Code == "BM_04" || b.Code == "BM_05").Select(b => b.Id).ToListAsync();
            var samples = await db.Samples.Where(s => s.Status == SampleStatuses.Received && s.ReceivedAt != null && bio.Contains(s.BiomaterialTypeId) && s.LabSectionId != null
                                                      && s.Order!.Status == OrderStatuses.Released && !s.Order.IsAnonymous && !db.Cells.Any(c => c.SampleId == s.Id))
                .OrderBy(s => s.Id).Take(34).ToListAsync();
            Assert.True(samples.Count >= 20, "пробірок для архіву: " + samples.Count);
            var now = DateTime.UtcNow;
            for (var i = 0; i < samples.Count; i++)
                samples[i].ReceivedAt = i < 18 ? now.AddDays(-15.5 + i * 0.05) : i < 28 ? now.AddDays(-10.7 + (i - 18) * 0.05) : now.AddDays(-9 + (i - 28) * 0.1);
            return await db.SaveChangesAsync();
        });
        await _f.InHoklAsync((_, db) => db.DisposalActs.ExecuteDeleteAsync());

        var report = await PrepareAsync();
        var stand2 = report["stand2"]!;
        Assert.True(stand2["storedCells"]!.GetValue<int>() > 20, stand2.ToJsonString());

        var (racks, acts, due) = await _f.InHoklAsync(async (sp, _) => (
            ToNode(await sp.GetRequiredService<BiobankService>().RacksAsync()),
            ToNode(await sp.GetRequiredService<RetentionService>().ActsAsync()),
            ToNode(await sp.GetRequiredService<RetentionService>().DisposalDueAsync(null, null))));
        // біобанк відкривається на першому штативі за кодом — кріобокс морозильної камери, заповнений
        var first = racks.AsArray().First()!;
        Assert.Equal(HoklScreensSeeder.FreezerRackCode, first["code"]!.GetValue<string>());
        Assert.True(first["occupied"]!.GetValue<int>() >= 10);
        Assert.Contains(racks.AsArray(), r => r!["code"]!.GetValue<string>() == HoklScreensSeeder.FridgeRackCode && r["occupied"]!.GetValue<int>() > 0);

        Assert.Contains(acts.AsArray(), a => a!["status"]!.GetValue<string>() == "SIGNED" && a["signed"]!.GetValue<int>() == a["commissionSize"]!.GetValue<int>() && a["commissionSize"]!.GetValue<int>() >= 2);
        Assert.Contains(acts.AsArray(), a => a!["status"]!.GetValue<string>() == "COMPOSED" && a["commissionSize"]!.GetValue<int>() >= 2 && a["signed"]!.GetValue<int>() == 0);
        Assert.All(acts.AsArray(), a => Assert.Matches(@"^АУ-\d{4}-\d{5}$", a!["number"]!.GetValue<string>()));
        Assert.True(due["total"]!.GetValue<int>() > 0, due.ToJsonString());

        // списані пробірки мають статус «утилізовано», а друкована форма акта — рядки з номерами направлень
        var signed = acts.AsArray().First(a => a!["status"]!.GetValue<string>() == "SIGNED")!;
        var html = await _f.InHoklAsync((sp, _) => sp.GetRequiredService<RetentionService>().ActHtmlAsync(signed["id"]!.GetValue<string>()));
        Assert.Contains("Голова", html);
        Assert.DoesNotContain("DEMO", html);
        Assert.Equal(0, await _f.InHoklAsync((_, db) => db.Cells.AsNoTracking().CountAsync(c => c.IsDisposed && c.Sample!.Status != SampleStatuses.Disposed)));

        // повторна підготовка не плодить актів і не переповнює штатив
        var count = acts.AsArray().Count;
        await PrepareAsync();
        var again = await _f.InHoklAsync(async (sp, _) => ToNode(await sp.GetRequiredService<RetentionService>().ActsAsync()));
        Assert.InRange(again.AsArray().Count, count, count + 1);
        Assert.InRange(await _f.InHoklAsync((_, db) => db.Cells.AsNoTracking().CountAsync(c => c.RackId == HoklScreensSeeder.FridgeRackId && c.SampleId != null && !c.IsDisposed)), 1, 96);
    }

    // ------------------------------------------------------------------ 3. схожа картка пацієнта

    [Fact]
    public async Task Patient_search_shows_a_near_duplicate_card_on_the_first_row()
    {
        var report = await PrepareAsync();
        Assert.NotNull(report["stand2"]!["duplicatePatient"]);
        var twin = await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().SingleAsync(p => p.Id == HoklScreensSeeder.DuplicateTwinId));
        var admin = await _f.HoklAsync("admin");
        var page = await Json(await admin.GetAsync($"{Base}/patients?search={Uri.EscapeDataString(twin.LastName!)}&page=1&pageSize=25"));
        var firstRow = page["items"]!.AsArray().First()!;
        Assert.Equal(twin.Caption, firstRow["fullName"]?.GetValue<string>() ?? firstRow["caption"]!.GetValue<string>());
        var dups = await Json(await admin.GetAsync($"{Base}/patients/{firstRow["id"]!.GetValue<string>()}/duplicates"));
        var item = dups["items"]!.AsArray().First()!;
        Assert.Contains("збіг ПІБ і дати народження", item["reasons"]!.AsArray().Select(x => x!.GetValue<string>()));

        // повторна підготовка не створює третьої картки
        await PrepareAsync();
        Assert.Equal(2, await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().CountAsync(p => p.Caption == twin.Caption && p.Birthday == twin.Birthday && p.RecordState != RecordStates.Deleted)));
    }

    // ------------------------------------------------------------------ 4. прилад без зв'язку

    [Fact]
    public async Task Blood_gas_analyzer_of_the_icu_is_long_offline_with_a_queue_to_reroute_without_touching_the_gateway_badge()
    {
        var report = await PrepareAsync();
        Assert.True(report["stand2"]!["offlineQueue"]!.GetValue<int>() > 0, report["stand2"]!.ToJsonString());
        var admin = await _f.HoklAsync("admin");
        var summary = await Json(await admin.GetAsync($"{Base}/work/summary"));
        var tile = summary["analyzers"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == report["stand2"]!["offlineAnalyzer"]!.GetValue<string>())!;
        Assert.True(tile["longOffline"]!.GetValue<bool>());
        Assert.True(tile["queue"]!.GetValue<int>() > 0, tile.ToJsonString());
        var view = await Json(await admin.GetAsync($"{Base}/work/by-analyzer/{tile["id"]!.GetValue<string>()}"));
        Assert.True(view["total"]!.GetValue<int>() > 0);

        // лічильник шлюзу рахує лише прилади з налаштованим з'єднанням — газоаналізатора ВАІТ серед них немає
        var gateway = await _f.InHoklAsync((sp, _) => sp.GetRequiredService<ConnectorService>().GatewayStatusAsync());
        Assert.DoesNotContain(gateway.Analyzers, a => a.Code == HoklScreensSeeder.OfflineAnalyzerCode && a.IsActive);
    }

    // ------------------------------------------------------------------ 5. перевірка відновлення

    [Fact]
    public async Task Backup_check_creates_a_tenant_backup_verified_by_restore_and_keeps_only_the_latest()
    {
        var scopes = _f.Services.GetRequiredService<IServiceScopeFactory>();
        await HoklScreensSeeder.RunBackupCheckAsync(scopes, HoklDemoSeeder.DefaultTenantId, NullLogger.Instance);
        await HoklScreensSeeder.RunBackupCheckAsync(scopes, HoklDemoSeeder.DefaultTenantId, NullLogger.Instance);
        var rows = await _f.InHoklAsync((_, db) => db.DbBackups.AsNoTracking().Where(b => b.Note == HoklScreensSeeder.BackupCheckNote).ToListAsync());
        var b = Assert.Single(rows);
        Assert.Equal("OK", b.Status);
        Assert.Equal("OK", b.VerifyStatus);
        Assert.True(b.VerifyTables > 10 && b.VerifyRows > 100, b.VerifyMessage);
        Assert.NotNull(b.VerifiedAt);
        await _f.InHoklAsync(async (sp, _) => { await sp.GetRequiredService<DbMaintenanceService>().DeleteBackupAsync(b.Id); return 0; });
    }

    // ------------------------------------------------------------------ 6. патоморфологія

    [Fact]
    public async Task Pathology_staff_of_the_demo_tenant_has_a_pathologist_a_histotechnician_and_a_registrar()
    {
        var staff = await Json(await (await _f.HoklAsync("admin")).GetAsync($"{Base}/pathology/staff"));
        Assert.Contains(staff["pathologists"]!.AsArray(), p => p!["id"]!.GetValue<string>() == HoklDemoSeeder.EmployeeId("pathologist"));
        Assert.Contains(staff["assistants"]!.AsArray(), p => p!["id"]!.GetValue<string>() == HoklDemoSeeder.EmployeeId("histotech"));
        var registrar = await _f.InHoklAsync((_, db) => db.Employees.AsNoTracking().Include(e => e.LabSettings).SingleAsync(e => e.Id == HoklDemoSeeder.EmployeeId("path-registrar")));
        Assert.Contains("PATHOLOGY_REGISTRAR", registrar.LabRoles);
        Assert.True(registrar.LabSettings!.IsActive);
    }
}

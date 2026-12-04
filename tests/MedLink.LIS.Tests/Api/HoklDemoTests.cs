using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>Сервер з демо-організацією ХОКЛ (коротка історія) і ввімкненим пультом показу.</summary>
public class HoklApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Hokl:Enabled"] = "true",
        ["Lab:Hokl:Days"] = "4",
        ["Lab:Hokl:OrdersPerDay"] = "60",
        ["Lab:Hokl:KpiYears"] = "0",
        ["Lab:StandConsole:Enabled"] = "true",
        // фонова копія з перевіркою відновлення під час «Підготовки стенду» (S2) у тестах не запускається — тест викликає її напряму
        ["Lab:Hokl:BackupCheck"] = "false"
    };

    private readonly Dictionary<string, HttpClient> _clients = new();
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Клієнт від імені співробітника ХОКЛ (ключ із HoklData.Staff).</summary>
    public async Task<HttpClient> HoklAsync(string key)
    {
        await _lock.WaitAsync();
        try
        {
            if (_clients.TryGetValue(key, out var existing)) return existing;
            var staff = HoklData.Staff.Single(s => s.Key == key);
            var employeeId = HoklDemoSeeder.EmployeeId(key);
            var identity = "test-user-hokl-" + key;
            using (var scope = Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                await db.RunAsTenantAsync(HoklDemoSeeder.DefaultTenantId, async () =>
                {
                    var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId)
                        ?? throw new InvalidOperationException($"Демо-організацію ХОКЛ не засіяно: співробітника «{key}» немає (див. журнал сідера)");
                    (await db.Persons.FirstAsync(p => p.Id == employee.PersonId)).UserId = identity;
                    await db.SaveChangesAsync();
                });
            }
            var c = await AsAsync(new TestTenant(HoklDemoSeeder.DefaultTenantId, "", employeeId, identity, ProfileId(staff.Role)));
            _clients[key] = c;
            return c;
        }
        finally { _lock.Release(); }
    }

    public async Task<T> InHoklAsync<T>(Func<IServiceProvider, LisDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(HoklDemoSeeder.DefaultTenantId, () => action(scope.ServiceProvider, db));
    }
}

[CollectionDefinition("hokl")]
public class HoklCollection : ICollectionFixture<HoklApiFactory> { }

[Collection("hokl")]
public class HoklDemoTests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklDemoTests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static int I(JsonNode? n) => n!.GetValue<int>();

    [Fact]
    public async Task Seeder_builds_organization_and_history_and_is_idempotent()
    {
        var admin = await _f.HoklAsync("admin");
        var status = await Json(await admin.GetAsync($"{Base}/stand-console/status"));
        Assert.True(status["demoOrganization"]!.GetValue<bool>());
        var counts = status["counts"]!;
        Assert.True(I(counts["departments"]) >= HoklData.Departments.Length);
        Assert.True(I(counts["employees"]) >= HoklData.Staff.Length);
        // крім приладів і районних лікарень ХОКЛ у тенанті є загальні записи каталогу (прилади mis_catalog, клініка-платник billing.json)
        Assert.True(I(counts["analyzers"]) >= HoklData.Analyzers.Length);
        Assert.True(I(counts["districts"]) >= HoklData.Districts.Length);
        Assert.True(I(counts["orders"]) > 100, "історія замовлень");
        Assert.True(I(counts["citoOrders"]) > 0);
        Assert.True(I(counts["results"]) > I(counts["orders"]));

        // повторний запуск сідера нічого не дублює
        var again = await _f.InHoklAsync(async (sp, db) =>
        {
            var seeder = sp.GetRequiredService<HoklDemoSeeder>();
            var before = await seeder.CountsAsync();
            await seeder.SeedAsync();
            return (before, after: await seeder.CountsAsync());
        });
        Assert.Equal(again.before, again.after);

        // пацієнти вигадані (зі словника генератора) і не збігаються з персоналом
        var patientNames = await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().Select(p => p.LastName).Distinct().ToListAsync());
        Assert.True(patientNames.Count > 20);
        Assert.DoesNotContain(patientNames, n => HoklData.Staff.Any(s => s.LastName == n));
    }

    [Fact]
    public async Task Startup_seeding_commits_each_stage_separately_without_an_ambient_transaction()
    {
        await _f.HoklAsync("admin");
        // як під час старту: лише контекст тенанта, без спільної транзакції — кожен етап відкриває й фіксує власну
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var seeder = scope.ServiceProvider.GetRequiredService<HoklDemoSeeder>();
        using (db.Tenant.RunAs(HoklDemoSeeder.DefaultTenantId))
        using (db.Division.RunAs(null))
        {
            var before = await db.RunInTenantAsync(() => seeder.CountsAsync());
            await seeder.SeedAsync();
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Equal(before, await db.RunInTenantAsync(() => seeder.CountsAsync()));
            // маркери етапів зафіксовано окремо (структура, історія, патоморфологія, закриття застарілих і TAT)
            var markers = new[] { HoklDemoSeeder.OrgMarker, HoklDemoSeeder.HistoryMarker, HoklPathologySeeder.Marker, HoklLiveRepair.Marker, HoklLiveRepair.TatMarker }
                .Select(SeedService.MarkerCode).ToList();
            Assert.Equal(markers.Count, await db.RunInTenantAsync(() => db.SeedMarkers.AsNoTracking().CountAsync(m => markers.Contains(m.Code))));
        }
    }

    [Fact]
    public async Task Pathology_department_has_staff_and_a_case_with_slide_images_and_annotations()
    {
        // ролі патоморфології в штаті ХОКЛ (для роликів: реєстратор, патологоанатом, гістолог; економіст і епідеміолог — FINANCIER і QUALITY_MANAGER)
        foreach (var role in new[] { "PATHOLOGY_REGISTRAR", "PATHOLOGIST", "HISTOTECHNICIAN", "FINANCIER", "QUALITY_MANAGER" })
            Assert.Contains(HoklData.Staff, s => s.Role == role);
        var pathDivision = DeterministicGuid.For("hokl:division:" + HoklData.LabPath);
        var staff = await _f.InHoklAsync((_, db) => db.Employees.AsNoTracking().Include(e => e.LabSettings)
            .Where(e => e.DepartmentId == pathDivision).Select(e => e.LabSettings!.LabRoles).ToListAsync());
        Assert.Contains(staff, r => r.Contains("PATHOLOGIST"));
        Assert.Contains(staff, r => r.Contains("PATHOLOGY_REGISTRAR"));
        Assert.Contains(staff, r => r.Contains("HISTOTECHNICIAN"));

        var cases = await _f.InHoklAsync((_, db) => db.PathReferrals.AsNoTracking().CountAsync());
        Assert.True(cases >= 3, "справи патоморфології ХОКЛ");
        var slide = await _f.InHoklAsync((_, db) => db.PathSlides.AsNoTracking().Where(s => s.WsiImageId != null).OrderBy(s => s.Code).FirstOrDefaultAsync());
        Assert.NotNull(slide);
        var pathologist = await _f.HoklAsync("pathologist");
        Assert.Equal(HttpStatusCode.OK, (await pathologist.GetAsync($"{Base}/pathology/slides/{slide!.Id}/dzi")).StatusCode);
        var annotations = await _f.InHoklAsync((_, db) => db.PathSlideAnnotations.AsNoTracking().CountAsync(a => a.SlideId == slide.Id));
        Assert.True(annotations > 0, "анотації патологоанатома на скельці");

        // справа «біопсія товстої кишки» проведена повністю: висновок з МКХ-О підписано (раніше сід лишав її непідписаною)
        var signed = await _f.InHoklAsync((_, db) => db.PathReports.AsNoTracking().Where(r => r.SignedAt != null).Select(r => new { r.IcdoTopo, r.IcdoMorph }).ToListAsync());
        Assert.Contains(signed, r => r.IcdoTopo == "C18.7" && r.IcdoMorph == "8148/0");
    }

    [Fact]
    public async Task Kdl_analyzers_on_emulators_have_channel_maps_from_seed()
    {
        // OKL-HEMA, OKL-COAG, OKL-COBAS-E402 підключаються до емуляторів стенду — карта каналів має бути засіяна, без ручного копіювання
        var maps = await _f.InHoklAsync((_, db) => db.Analyzers.AsNoTracking().Include(a => a.ParameterMap)
            .Where(a => a.Code == "OKL-HEMA" || a.Code == "OKL-COAG" || a.Code == "OKL-COBAS-E402" || a.Code == "OKL-ABL800-URG")
            .ToDictionaryAsync(a => a.Code, a => a.ParameterMap.Select(m => m.AnalyzerCode + "=" + m.TestCode).ToHashSet()));
        Assert.Equal(4, maps.Count);
        Assert.Contains("NEUT%=NEUT_PCT", maps["OKL-HEMA"]);
        Assert.Contains("WBC=WBC", maps["OKL-HEMA"]);
        Assert.Contains("FIB=FIBRINOGEN", maps["OKL-COAG"]);
        Assert.Contains("INR=INR", maps["OKL-COAG"]);
        Assert.Contains("TROPT=TROP_I", maps["OKL-COBAS-E402"]);
        Assert.Contains("TSH=TSH", maps["OKL-COBAS-E402"]);
        Assert.Contains("pH=PH", maps["OKL-ABL800-URG"]);
        foreach (var (code, map) in maps) Assert.Equal(HoklData.ChannelMapFor(code).Length, map.Count);
    }

    [Fact]
    public async Task Mass_casualty_registers_temporary_cards_with_trauma_panel_labels_and_queue()
    {
        var registrar = await _f.HoklAsync("registrar");
        var created = await Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/register", new
        {
            victims = new object[] { new { gender = "M", approxAge = 35 }, new { gender = "F", approxAge = 50 }, new { gender = (string?)null, approxAge = (int?)null } }
        }));
        Assert.Equal(3, I(created["count"]));
        var items = created["items"]!.AsArray();
        Assert.StartsWith("Невідомий", items[0]!["caption"]!.GetValue<string>());
        Assert.StartsWith("Невідома", items[1]!["caption"]!.GetValue<string>());
        Assert.All(items, i => Assert.NotEmpty(i!["barcodes"]!.AsArray()));

        var panel = await Json(await registrar.GetAsync($"{Base}/mass-casualty/panel"));
        Assert.Contains(panel["tests"]!.AsArray(), t => t!["code"]!.GetValue<string>() == "LACTATE");

        var pdf = await registrar.GetAsync(created["labelsUrl"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        var queue = await Json(await registrar.GetAsync($"{Base}/mass-casualty/queue"));
        var orderIds = items.Select(i => i!["orderId"]!.GetValue<string>()).ToHashSet();
        var mine = queue["items"]!.AsArray().Where(q => orderIds.Contains(q!["orderId"]!.GetValue<string>())).ToList();
        Assert.Equal(3, mine.Count);
        Assert.All(mine, q => Assert.Equal("WAITING", q!["stage"]!.GetValue<string>()));
        Assert.All(mine, q => Assert.True(I(q!["tests"]) >= 10));

        // лаборант теж реєструє; медсестра без права — ні
        var tech = await _f.HoklAsync("tech1");
        Assert.Equal(HttpStatusCode.Created, (await tech.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 51 })).StatusCode);
        var economist = await _f.HoklAsync("economist");
        Assert.Equal(HttpStatusCode.Forbidden, (await economist.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 1 })).StatusCode);
    }

    [Fact]
    public async Task Temporary_card_is_identified_and_merged_into_real_patient()
    {
        var registrar = await _f.HoklAsync("registrar");
        var created = await Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 2, gender = "M", approxAge = 40 }));
        var first = created["items"]![0]!;
        var second = created["items"]![1]!;
        var tempId = first["patientId"]!.GetValue<string>();
        var orderId = first["orderId"]!.GetValue<string>();

        // нова справжня картка
        await Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/patients/{tempId}/identify", new
        {
            newPatient = new { lastName = "Гордієнко", firstName = "Тарас", middleName = "Іванович", gender = "M", birthDate = "1985-04-12" }
        }));
        var target = await _f.InHoklAsync(async (_, db) =>
        {
            var order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId);
            var p = await db.Patients.AsNoTracking().FirstAsync(x => x.Id == order.PatientId);
            var temp = await db.Patients.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == tempId);
            return (p.Id, p.LastName, tempState: temp.RecordState);
        });
        Assert.NotEqual(tempId, target.Id);
        Assert.Equal("Гордієнко", target.LastName);
        Assert.Equal(MedLink.LIS.Api.Data.Entities.RecordStates.Deleted, target.tempState);

        var queue = await Json(await registrar.GetAsync($"{Base}/mass-casualty/queue"));
        Assert.DoesNotContain(queue["items"]!.AsArray(), q => q!["patientId"]!.GetValue<string>() == tempId);

        // основною не може бути інша тимчасова картка; повторна ідентифікація справжньої картки неможлива
        var secondId = second["patientId"]!.GetValue<string>();
        var third = await Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 1 }));
        Assert.Equal(HttpStatusCode.Conflict, (await registrar.PostAsJsonAsync($"{Base}/mass-casualty/patients/{secondId}/identify",
            new { targetPatientId = third["items"]![0]!["patientId"]!.GetValue<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await registrar.PostAsJsonAsync($"{Base}/mass-casualty/patients/{target.Id}/identify",
            new { targetPatientId = secondId })).StatusCode);

        // наявна картка
        await Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/patients/{secondId}/identify", new { targetPatientId = target.Id }));
        var merged = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().CountAsync(o => o.PatientId == target.Id));
        Assert.Equal(2, merged);
    }

    [Fact]
    public async Task District_hospitals_summary_and_act_in_pdf_and_xlsx()
    {
        var economist = await _f.HoklAsync("economist");
        var from = DateTime.UtcNow.AddDays(-10).ToString("yyyy-MM-dd");
        var to = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        var summary = await Json(await economist.GetAsync($"{Base}/analytics/districts?from={from}&to={to}"));
        var items = summary["items"]!.AsArray();
        Assert.True(items.Count >= HoklData.Districts.Length);
        Assert.Contains(items, i => i!["name"]!.GetValue<string>().Contains("Чугуївськ") || i!["organizationName"]?.GetValue<string>()?.Contains("Чугуїв") == true);
        var busiest = items.OrderByDescending(i => I(i!["orders"])).First()!;
        Assert.True(I(busiest["orders"]) > 0, "районні замовлення в історії");
        Assert.Equal(items.Sum(i => I(i!["orders"])), I(summary["totals"]!["orders"]));

        var payerId = busiest["payerId"]!.GetValue<string>();
        var act = await Json(await economist.GetAsync($"{Base}/analytics/districts/{payerId}/act?from={from}&to={to}"));
        var rows = act["rows"]!.AsArray();
        Assert.NotEmpty(rows);
        var sum = rows.Sum(r => r!["sum"]!.GetValue<decimal>());
        Assert.Equal(sum, act["totalRow"]!["sum"]!.GetValue<decimal>());
        Assert.Equal(busiest["amount"]!.GetValue<decimal>() > 0, sum > 0);
        // правило B1: в акті — назва послуги, без службового коду PROF_*
        Assert.DoesNotContain(act["columns"]!.AsArray(), c => c!["key"]!.GetValue<string>() == "code");
        Assert.All(rows, r => Assert.DoesNotMatch(@"^[A-Z][A-Z0-9]*(_[A-Z0-9]+)+$", r!["name"]!.GetValue<string>()));

        var pdf = await economist.GetAsync($"{Base}/analytics/districts/{payerId}/act?from={from}&to={to}&format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var xlsx = await economist.GetAsync($"{Base}/analytics/districts/{payerId}/act?from={from}&to={to}&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString((await xlsx.Content.ReadAsByteArrayAsync())[..2]));

        Assert.Equal(HttpStatusCode.NotFound, (await economist.GetAsync($"{Base}/analytics/districts/{Guid.NewGuid()}/act")).StatusCode);
    }

    [Fact]
    public async Task Stand_console_events_use_real_services_and_reset_restores_initial_state()
    {
        var admin = await _f.HoklAsync("admin");
        var initial = (await Json(await admin.GetAsync($"{Base}/stand-console/status")))["counts"]!;

        var analyzer = await Json(await admin.PostAsync($"{Base}/stand-console/events/analyzer-result", null));
        Assert.True(I(analyzer["accepted"]) >= 5);
        Assert.Equal(0, I(analyzer["unmatched"]));
        Assert.Equal(0, I(analyzer["critical"]));

        var critical = await Json(await admin.PostAsync($"{Base}/stand-console/events/critical", null));
        Assert.True(I(critical["critical"]) >= 1);
        var criticalOrder = critical["orderId"]!.GetValue<string>();
        var worklist = await _f.InHoklAsync((_, db) => db.OrderTests.AsNoTracking().CountAsync(t => t.OrderId == criticalOrder && t.Result != null));
        Assert.True(worklist >= 5);

        var mis = await Json(await admin.PostAsJsonAsync($"{Base}/stand-console/events/mis-referral", new { }));
        Assert.NotNull(mis["referralNumber"]);
        var mass = await Json(await admin.PostAsJsonAsync($"{Base}/stand-console/events/mass-casualty", new { count = 4 }));
        Assert.Equal(4, I(mass["count"]));

        // інші ролі пульт не бачать
        Assert.Equal(HttpStatusCode.Forbidden, (await (await _f.HoklAsync("tech2")).GetAsync($"{Base}/stand-console/status")).StatusCode);

        var reset = await Json(await admin.PostAsync($"{Base}/stand-console/reset", null));
        var counts = reset["counts"]!;
        Assert.False(await _f.InHoklAsync((_, db) => db.Orders.AnyAsync(o => o.Id == criticalOrder)));
        Assert.Equal(0, await _f.InHoklAsync(async (_, db) => (await MassCasualtyService.TemporaryPatientIdsAsync(db)).Count));
        Assert.Equal(I(initial["analyzers"]), I(counts["analyzers"]));
        Assert.Equal(I(initial["districts"]), I(counts["districts"]));
        Assert.Equal(I(initial["employees"]), I(counts["employees"]));
        Assert.True(I(counts["orders"]) > 100);
        Assert.InRange(I(counts["orders"]), I(initial["orders"]) * 0.8, I(initial["orders"]) * 1.2 + 10);

        // скидання торкається лише демо-організації: дані основного тенанта на місці
        var mainOrders = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/orders?take=5"));
        Assert.NotNull(mainOrders);
    }
}

[Collection("api")]
public class StandConsoleDisabledTests
{
    private readonly LisApiFactory _f;
    public StandConsoleDisabledTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Stand_console_is_absent_when_not_enabled_in_configuration()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var status = await admin.GetAsync("/api/v1/lab/stand-console/status");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.Contains("\"enabled\":false", await status.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/v1/lab/stand-console/reset", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/v1/lab/stand-console/events/critical", null)).StatusCode);
    }
}

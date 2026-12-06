// Інтеграційні тести API: WebApplicationFactory + тимчасова БД PostgreSQL, повний процес за ролями, негативні переходи, ВКЯ lockout
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Services.DistributedCacheService;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MedLink.LIS.Tests.Api;

public sealed class ManualClock : TimeProvider
{
    private long _offsetTicks;
    public TimeSpan Offset => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));
    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
    public void Reset() => Interlocked.Exchange(ref _offsetTicks, 0);
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
}

public class LisApiFactory : WebApplicationFactory<Program>
{
    public ManualClock Clock { get; } = new();
    public const string AdminIdentityUserId = "00000000-0000-4000-8000-00000000a001";

    private static readonly string[] DemoEmployees = { DemoDataSeeder.Admin, DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Courier, DemoDataSeeder.Registrar, DemoDataSeeder.Pathologist, DemoDataSeeder.Histotechnician, DemoDataSeeder.LabHead, DemoDataSeeder.QualityManager, DemoDataSeeder.Bacteriologist, DemoDataSeeder.Auditor, DemoDataSeeder.CourierMan };
    private readonly string _connectionString;
    private readonly bool _keepDatabase;

    public LisApiFactory() => (_connectionString, _keepDatabase) = OpenDatabase();

    /// <summary>Тимчасова БД тесту (видаляється в Dispose); похідні фабрики можуть повернути збережену БД (keep = true), яку Dispose не чіпає.</summary>
    protected virtual (string ConnectionString, bool Keep) OpenDatabase() => (TestDatabase.Create(), false);
    private readonly ConcurrentDictionary<string, bool> _selected = new();
    private readonly Dictionary<string, Guid> _roleIds = new();
    private readonly Dictionary<string, Guid> _employeeProfileIds = new();
    private readonly Dictionary<string, Guid> _profileIds = new();
    private readonly Dictionary<string, string> _divisionIds = new();
    private string? _tenantId;

    public Guid RoleId(string labRole)
    {
        EnsureServer();
        return _roleIds[labRole];
    }

    public Guid ProfileId(string labRole)
    {
        EnsureServer();
        return _profileIds[labRole];
    }

    public string TenantId
    {
        get
        {
            EnsureServer();
            return _tenantId!;
        }
    }

    public string DivisionId(string code)
    {
        EnsureServer();
        return _divisionIds[code];
    }

    private void EnsureServer() => _ = Server;

    /// <summary>Файлове сховище цифрових скелець тестового сервера (тимчасовий каталог, прибирається під час Dispose).</summary>
    public string WsiDir { get; } = Path.Combine(Path.GetTempPath(), "medlink-lis-tests", "wsi-" + Guid.NewGuid().ToString("N")[..12]);

    protected virtual IEnumerable<KeyValuePair<string, string?>> ExtraSettings => Array.Empty<KeyValuePair<string, string?>>();

    public static string IdentityFor(string employeeId) => employeeId == DemoDataSeeder.Admin ? AdminIdentityUserId : "test-user-" + employeeId;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Identity:IntrospectionClientSecret", "test-only-secret");
        builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = TestDatabase.App(_connectionString) + ";Options=-c app.tenant_id=00000000-0000-4000-8000-00000000b001",
            ["ConnectionStrings:MigratorConnection"] = _connectionString, // власник схеми тестової бази (обслуговування таблиць), а не база з appsettings
            ["Lab:SeedDemoData"] = "true",
            ["Lab:Kpi:CacheSeconds"] = "0", // кеш KPI вимкнено: тести пишуть дані й одразу читають показники
            ["Lab:Utilization:CacheSeconds"] = "0", // кеш звітів зайнятості вимкнено з тієї ж причини (рекомендації все одно рахують звіти паралельно)
            ["Ehealth:Mode"] = "Mock",
            ["Lab:PlatformWorker"] = "false",
            ["Lab:License:Tracking"] = "false",
            ["Lab:PublicBaseUrl"] = "http://localhost:5055",
            ["Lab:Wsi:StorageDir"] = WsiDir,
            ["Lab:Wsi:WaitSeconds"] = "900",
            ["Logging:LogLevel:Default"] = "Warning"
        }).AddInMemoryCollection(ExtraSettings));
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.AddSingleton<InMemoryDistributedCacheService>();
            services.AddSingleton<IDistributedCacheService>(sp => sp.GetRequiredService<InMemoryDistributedCacheService>());
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        // основний тенант стенду; демо-організація ХОКЛ (Lab:Hokl:Enabled) — окремий тенант
        _tenantId = db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Where(t => t.Id != MedLink.LIS.Api.Data.Seed.Hokl.HoklDemoSeeder.DefaultTenantId).Select(t => t.Id).SingleAsync()).GetAwaiter().GetResult();
        using var tenantScope = TestTenantScope.Enter(db, _tenantId);
        foreach (var division in db.Divisions.AsNoTracking())
            _divisionIds[division.Code] = division.Id;
        foreach (var labRole in RightsSeedHelper.Security.LabRoles)
        {
            _roleIds[labRole.Code] = db.Roles!.AsNoTracking().Where(r => r.Caption == labRole.Caption).Select(r => r.Id).Single();
            _profileIds[labRole.Code] = db.SecurityProfiles!.AsNoTracking().Where(p => p.Caption == labRole.Caption).Select(p => p.Id).Single();
        }
        foreach (var employeeId in DemoEmployees)
        {
            var employee = db.Employees.Include(e => e.LabSettings).First(e => e.Id == employeeId);
            if (employeeId != DemoDataSeeder.Admin)
                db.Persons.First(p => p.Id == employee.PersonId).UserId = IdentityFor(employeeId);
            _employeeProfileIds[employeeId] = _profileIds[employee.LabSettings!.LabRoles[0]];
        }
        db.SaveChanges();
        return host;
    }

    public string OwnerConnectionString => _connectionString;
    public string AppConnectionString => TestDatabase.App(_connectionString);

    public async Task<TestTenant> CreateTenantAsync(string labRole = LabRoles.Admin, TestTenantValues? values = null, string[]? otherRoles = null)
    {
        EnsureServer();
        var tenant = values == null
            ? new TestTenant(UuidV7.New(), UuidV7.New(), UuidV7.New(), "test-user-" + Guid.NewGuid().ToString("N"), _profileIds[labRole])
            : new TestTenant(values.TenantId, values.DepartmentId, values.EmployeeId, values.IdentityUserId, _profileIds[labRole]);
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenant.TenantId, async () =>
        {
            db.Tenants.Add(new TnTenant { Id = tenant.TenantId, Name = values?.TenantName ?? "Тестова організація " + tenant.TenantId[..8] });
            db.Divisions.Add(new TnDivision { Id = tenant.DepartmentId, Code = "LAB", Name = "Лабораторія", Type = DivisionTypes.Laboratory, Address = values?.DivisionAddress, Phone = values?.DivisionPhone, DepartmentTypeId = await db.EnumRecordIdAsync("DepartmentType", "02") });
            var person = values == null
                ? new CmnPerson { Id = Guid.NewGuid().ToString(), LastName = "Іншої", Name = "Організації", UserId = tenant.IdentityUserId }
                : new CmnPerson
                {
                    Id = values.PersonId, LastName = values.LastName, Name = values.FirstName, MiddleName = values.MiddleName, Birthday = values.Birthday,
                    GenderId = await db.EnumRecordIdAsync("Gender", values.GenderCode), Ipn = values.Ipn, Phone = values.Phone, Email = values.Email,
                    Location = values.Location, Description = values.Description, UserId = tenant.IdentityUserId
                };
            person.Caption = CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName);
            db.Persons.Add(person);
            db.Employees.Add(new OrgEmployee
            {
                Id = tenant.EmployeeId, PersonId = person.Id, Caption = person.Caption, DepartmentId = tenant.DepartmentId, WorkingStartDate = values?.WorkingStartDate,
                PositionTypeIds = new List<string> { await db.EnumRecordIdAsync("OrgPositionType", "0002") },
                LabSettings = new LabEmployeeSettings { EmployeeId = tenant.EmployeeId, LabRoles = new List<string> { labRole }.Concat(otherRoles ?? Array.Empty<string>()).ToList(), PositionName = values?.PositionName, DigitalSignatureCertId = values?.DigitalSignatureCertId },
                Membership = new IdMembership { Id = tenant.EmployeeId, TenantId = tenant.TenantId, UserId = person.Id, RoleIds = new List<Guid> { Guid.Parse("00000000-0000-4000-8000-00000000d001") } }
            });
            db.UserProfiles!.Add(new global::Core.Security.Models.UserProfile { Id = values?.UserProfileId ?? Guid.NewGuid(), UserId = Guid.Parse(tenant.EmployeeId), ProfileId = tenant.ProfileId });
            foreach (var role in otherRoles ?? Array.Empty<string>())
                db.UserProfiles!.Add(new global::Core.Security.Models.UserProfile { Id = Guid.NewGuid(), UserId = Guid.Parse(tenant.EmployeeId), ProfileId = _profileIds[role] });
            await db.SaveChangesAsync();
        });
        return tenant;
    }

    public async Task<TenantPair> CreateTenantPairAsync(TestTenantValues first, TestTenantValues second, string labRole = LabRoles.Admin)
    {
        var a = await CreateTenantAsync(labRole, first);
        var b = await CreateTenantAsync(labRole, second);
        return new TenantPair(a, await AsAsync(a), b, await AsAsync(b));
    }

    public async Task<HttpClient> AsAsync(TestTenant tenant)
    {
        var c = AsIdentity(tenant.IdentityUserId);
        var r = await c.PostAsJsonAsync("/api/account/authenticate/", new { profileId = tenant.ProfileId, userId = tenant.EmployeeId });
        if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Вибір профілю для {tenant.EmployeeId}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return c;
    }

    public async Task<HttpClient> AsNewEmployeeAsync(params string[] roles)
    {
        var created = await As(DemoDataSeeder.Admin).PostAsJsonAsync("/api/v1/lab/settings/users", new { fullName = "Тестовий Працівник " + Guid.NewGuid().ToString("N")[..6], labRoles = roles, departmentId = DivisionId(DemoDataSeeder.DeptCode), phone = "+380671112244" });
        var text = await created.Content.ReadAsStringAsync();
        if (!created.IsSuccessStatusCode) throw new InvalidOperationException($"Співробітник {string.Join(", ", roles)}: {(int)created.StatusCode} {text}");
        var id = System.Text.Json.Nodes.JsonNode.Parse(text)!["id"]!.GetValue<string>();
        var identity = "test-user-" + Guid.NewGuid().ToString("N");
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            using var tenantScope = TestTenantScope.Enter(db, TenantId);
            var employee = await db.Employees.FirstAsync(e => e.Id == id);
            (await db.Persons.FirstAsync(p => p.Id == employee.PersonId)).UserId = identity;
            await db.SaveChangesAsync();
        }
        return await AsAsync(new TestTenant(TenantId, DivisionId(DemoDataSeeder.DeptCode), id, identity, ProfileId(LabRoles.Ordered(roles)[0])));
    }

    /// <summary>Повний прогін іде паралельно з іншими колекціями на одній БД: службові операції (VACUUM, перевірка цілісності, архів)
    /// можуть чекати блокувань довше за типові 100 с HttpClient.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.Timeout = TimeSpan.FromMinutes(5);
    }

    public HttpClient AsIdentity(string identityUserId)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Add(TestAuthHandler.Header, identityUserId);
        return c;
    }

    public HttpClient As(string employeeId)
    {
        var c = AsIdentity(IdentityFor(employeeId));
        if (DemoEmployees.Contains(employeeId) && _selected.TryAdd(employeeId, true))
        {
            var profileId = _employeeProfileIds[employeeId];
            var r = Task.Run(() => c.PostAsJsonAsync("/api/account/authenticate/", new { profileId, userId = employeeId })).GetAwaiter().GetResult();
            if (!r.IsSuccessStatusCode)
            {
                _selected.TryRemove(employeeId, out _);
                throw new InvalidOperationException($"Вибір профілю для {employeeId}: {(int)r.StatusCode} {r.Content.ReadAsStringAsync().GetAwaiter().GetResult()}");
            }
        }
        return c;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!_keepDatabase) TestDatabase.Drop(_connectionString);
        try { if (Directory.Exists(WsiDir)) Directory.Delete(WsiDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

public sealed record TestTenant(string TenantId, string DepartmentId, string EmployeeId, string IdentityUserId, Guid ProfileId);

public sealed record TestTenantValues(string TenantId, string TenantName, string DepartmentId, string DivisionAddress, string DivisionPhone, string EmployeeId, string IdentityUserId,
    string PersonId, string LastName, string FirstName, string MiddleName, DateTime Birthday, string GenderCode, string Ipn, string Phone, string Email, string Location,
    string Description, DateTime WorkingStartDate, string PositionName, string DigitalSignatureCertId, Guid UserProfileId);

public sealed record TenantPair(TestTenant First, HttpClient FirstClient, TestTenant Second, HttpClient SecondClient);

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<LisApiFactory> { }

[Collection("api")]
public class ApiIntegrationTests
{
    private readonly LisApiFactory _f;
    public ApiIntegrationTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task AssertProblem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.Equal(status, r.StatusCode);
        Assert.Contains("\"title\"", text);
    }

    [Fact]
    public async Task Health_swagger_worklist_orders_respond()
    {
        var c = _f.As(DemoDataSeeder.Admin);
        var health = await Json(await c.GetAsync("/health"));
        Assert.Equal("Healthy", health["status"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/swagger/v1/swagger.json")).StatusCode);
        var wl = await Json(await c.GetAsync("/api/v1/lab/worklist?pageSize=5"));
        Assert.True(wl["total"]!.GetValue<int>() > 0);
        var orders = await Json(await c.GetAsync("/api/v1/lab/orders"));
        Assert.True(orders["total"]!.GetValue<int>() >= 8);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/lab/nothing")).StatusCode);
    }

    [Fact]
    public async Task Full_happy_path_by_roles_with_connector_and_report()
    {
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var courier = _f.As(DemoDataSeeder.Courier);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var admin = _f.As(DemoDataSeeder.Admin);

        // Реєстратор створює замовлення (біохімія + K)
        var order = await Json(await registrar.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000003", doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), profileIds = new[] { "PROF_BIOCHEM_BASE" }, testIds = new[] { "K" } }));
        var orderId = order["id"]!.GetValue<string>();
        Assert.Matches(@"^\d{4}-\d{6}$", order["orderNumber"]!.GetValue<string>());
        Assert.Equal("NEW", order["status"]!.GetValue<string>());
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        Assert.Equal(10, barcode.Length);

        // Медсестра пункту забору збирає пробірку
        var sample = await Json(await nurse.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        Assert.Equal("COLLECTED", sample["status"]!.GetValue<string>());
        // повторний забір → 409
        await AssertProblem(await nurse.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { }), HttpStatusCode.Conflict);

        // Кур'єр: маніфест → IN_TRANSIT → прийом із холодовим ланцюгом
        var manifest = await Json(await courier.PostAsJsonAsync("/api/v1/lab/logistics/manifests", new { originDepartmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), destinationDepartmentId = _f.DivisionId(DemoDataSeeder.DeptCode), courierName = "Ткаченко", temperatureDispatch = 5.0, barcodes = new[] { barcode } }));
        Assert.Equal("DISPATCHED", manifest["status"]!.GetValue<string>());
        var o2 = await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}"));
        Assert.Equal("IN_TRANSIT", o2["status"]!.GetValue<string>());
        var received = await Json(await tech.PostAsJsonAsync($"/api/v1/lab/logistics/manifests/{manifest["id"]}/receive", new { temperatureReceipt = 12.0, receivedBarcodes = new[] { barcode } }));
        Assert.Equal("RECEIVED", received["status"]!.GetValue<string>());
        Assert.True(received["isColdChainViolated"]!.GetValue<bool>());

        // Журнал секції заповнено при прийомі
        var journal = await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}/journal-entries"));
        Assert.True(journal.AsArray().Count >= 1);
        Assert.Matches(@"^\d{4}-\d{6}$", journal[0]!["journalNumber"]!.GetValue<string>());

        var detail = await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}"));
        Assert.Equal("RECEIVED", detail["status"]!.GetValue<string>());
        var tests = detail["tests"]!.AsArray();
        string TestId(string code) => tests.First(t => t!["testCode"]!.GetValue<string>() == code)!["id"]!.GetValue<string>();

        // Лаборант вводить результат вручну (нормальний → автоверифікація, released прогресивно)
        var row = await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{TestId("GLU")}", new { numericValue = 5.2 }));
        Assert.Equal("AUTO_VERIFIED", row["status"]!.GetValue<string>());
        Assert.Equal("NORMAL", row["flag"]!.GetValue<string>());
        Assert.NotNull(row["releasedAt"]);
        // Кур'єр не може вводити результати → 403
        await AssertProblem(await courier.PutAsJsonAsync($"/api/v1/lab/results/{TestId("UREA")}", new { numericValue = 5.0 }), HttpStatusCode.Forbidden);

        // Коннектор: реєстрація → конфіг → результати (критичний калій)
        var anon = _f.CreateClient();
        var reg = await Json(await anon.PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey = "DEMO-INSTALL-KEY-0001", hostName = "LAB-PC-1", osDescription = "Windows 11", version = "4.0.0" }));
        var apiKey = reg["apiKey"]!.GetValue<string>();
        var con = _f.CreateClient();
        con.DefaultRequestHeaders.Add("X-MedLink-ApiKey", apiKey);
        var config = await Json(await con.GetAsync("/api/v1/lab/connector/config"));
        Assert.Equal(new[] { "MINDRAY-BS-1", "MINDRAY_BS240", "SYSMEX-XN-1" }, config["analyzers"]!.AsArray().Select(a => a!["code"]!.GetValue<string>()).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Contains(config["analyzers"]!.AsArray(), a => a!["protocol"]!.GetValue<string>() == "HL7");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/lab/connector/config")).StatusCode);
        var accepted = await Json(await con.PostAsJsonAsync("/api/v1/lab/connector/results", new
        {
            analyzerId = config["analyzers"]!.AsArray().First(a => a!["code"]!.GetValue<string>() == DemoDataSeeder.MindrayCode)!["analyzerId"]!.GetValue<string>(), receivedAt = DateTime.UtcNow, isQc = false,
            results = new object[]
            {
                new { barcode, analyzerCode = "K", value = "6.9", unit = "mmol/L", flags = "H", measuredAt = DateTime.UtcNow },
                new { barcode, analyzerCode = "Crea", value = "88", unit = "umol/L", flags = "N" },
                new { barcode, analyzerCode = "Urea", value = "5.1", flags = "N" },
                new { barcode, analyzerCode = "ALT", value = "25", flags = "N" },
                new { barcode, analyzerCode = "AST", value = "22", flags = "N" },
                new { barcode, analyzerCode = "TBIL", value = "10.5", flags = "N" },
                new { barcode, analyzerCode = "TP", value = "72", flags = "N" },
                new { barcode = "99999999", analyzerCode = "GLU", value = "5.0" }
            }
        }));
        Assert.Equal(7, accepted["matched"]!.GetValue<int>());
        Assert.Single(accepted["unmatched"]!.AsArray());
        var unmatched = await Json(await admin.GetAsync("/api/v1/lab/results/unmatched"));
        Assert.Contains(unmatched.AsArray(), u => u!["barcode"]!.GetValue<string>() == "99999999");

        var kRow = await Json(await admin.GetAsync($"/api/v1/lab/results/{TestId("K")}"));
        Assert.Equal("CRIT_HIGH", kRow["flag"]!.GetValue<string>());
        Assert.Equal("NEEDS_REVIEW", kRow["status"]!.GetValue<string>());

        // Лаборант не може верифікувати → 403; лікар без коментаря до критичного → 400
        await AssertProblem(await tech.PostAsJsonAsync($"/api/v1/lab/results/{TestId("K")}/verify", new { }), HttpStatusCode.Forbidden);
        await AssertProblem(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{TestId("K")}/verify", new { }), HttpStatusCode.BadRequest);
        // Видача до верифікації → 409
        await AssertProblem(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }), HttpStatusCode.Conflict);

        await AssertProblem(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{TestId("K")}/verify", new { comment = "Гіперкаліємія, лікаря повідомлено" }), HttpStatusCode.Conflict);
        await Json(await doctor.PostAsJsonAsync("/api/v1/lab/panic-calls", new { resultId = kRow["resultId"]!.GetValue<string>(), doctorName = "Іванчук М.П.", phone = "+380501234567", readbackConfirmed = true }));
        var verified = await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{TestId("K")}/verify", new { comment = "Гіперкаліємія, лікаря повідомлено" }));
        Assert.Equal("VERIFIED", verified["status"]!.GetValue<string>());
        var batchIds = tests.Select(t => t!["id"]!.GetValue<string>()).ToArray();
        var batch = await Json(await doctor.PostAsJsonAsync("/api/v1/lab/results/verify-batch", new { orderTestIds = batchIds, confirmedAbnormalIds = batchIds }));
        Assert.True(batch["verified"]!.GetValue<int>() >= 1);

        var beforeRelease = await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}"));
        Assert.Equal("COMPLETED", beforeRelease["status"]!.GetValue<string>());
        var released = await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
        Assert.Equal("RELEASED", released["status"]!.GetValue<string>());
        var token = released["verifyToken"]!.GetValue<string>();
        var verify = await Json(await anon.GetAsync($"/api/v1/lab/verify/{token}"));
        Assert.True(verify["valid"]!.GetValue<bool>());
        // сторінка перевірки за QR: дата видачі «dd.MM.yyyy HH:mm» за київським часом
        var page = await (await anon.GetAsync($"/verify/{token}")).Content.ReadAsStringAsync();
        var releasedAt = released["releasedAt"]!.GetValue<DateTime>().ToUniversalTime();
        var kyiv = MedLink.LIS.Api.Infrastructure.LabClock.ToLab(releasedAt, MedLink.LIS.Api.Infrastructure.LabClock.Zone("Europe/Kyiv"));
        Assert.Contains(kyiv.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture), page);

        var html = await admin.GetAsync($"/api/v1/lab/orders/{orderId}/report");
        Assert.Equal(HttpStatusCode.OK, html.StatusCode);
        Assert.Contains("text/html", html.Content.Headers.ContentType!.MediaType);
        Assert.Contains("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ", await html.Content.ReadAsStringAsync());
        var pdf = await admin.GetAsync($"/api/v1/lab/orders/{orderId}/report.pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);

        // Портал: усі тести відкриті, прогрес 100%
        var portal = await Json(await admin.GetAsync($"/api/v1/lab/portal/0b000000-0000-0000-0000-000000000003/orders/{orderId}"));
        Assert.Equal(100, portal["progress"]!["percent"]!.GetValue<int>());
        Assert.True(portal["tests"]!.AsArray().Count >= 8);

        // Переходи для поточного статусу
        var transitions = await Json(await doctor.GetAsync($"/api/v1/lab/orders/{orderId}/transitions"));
        Assert.Contains(transitions["allowedActions"]!.AsArray(), a => a!["action"]!.GetValue<string>() == "REOPEN");
    }

    [Fact]
    public async Task Qc_1_3s_creates_lockout_which_blocks_autoverification_until_resolved()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        // Mindray L1 GLU: ціль 4.2 ± 0.15 → 4.8 = z 4.0 → 1_3s
        var qc = await Json(await tech.PostAsJsonAsync("/api/v1/lab/qc/results", new { qcMaterialId = "09c00000-0000-0000-0000-000000000003", testCode = "GLU", measuredValue = 4.8 }));
        Assert.True(qc["isRejection"]!.GetValue<bool>());
        Assert.True(qc["lockoutEnforced"]!.GetValue<bool>());
        var lockoutId = qc["lockoutId"]!.GetValue<string>();
        var lj = await Json(await tech.GetAsync("/api/v1/lab/qc/levey-jennings?testCode=GLU&materialId=09c00000-0000-0000-0000-000000000003"));
        Assert.Equal("LOCKOUT", lj["currentStatus"]!.GetValue<string>());
        // лаборант не може розблокувати → 403
        await AssertProblem(await tech.PostAsJsonAsync($"/api/v1/lab/qc/lockouts/{lockoutId}/resolve", new { cause = "x", action = "y" }), HttpStatusCode.Forbidden);
        var resolved = await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/qc/lockouts/{lockoutId}/resolve", new { cause = "Калібрувальна крива застаріла", action = "Перекалібровано, повторний контроль у нормі", comment = "ок" }));
        Assert.NotNull(resolved["resolvedAt"]);
        Assert.Contains("ПРОТОКОЛ РОЗБЛОКУВАННЯ", resolved["protocolText"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("biomaterials", """{"code":"BM_T1","name":"Тестовий біоматеріал","stabilityHours":12}""", """{"name":"Тестовий біоматеріал (змінено)"}""")]
    [InlineData("tube-types", """{"code":"TUBE_T1","name":"Тестова пробірка","colorCode":"#123456","volumeMl":2}""", """{"volumeMl":3}""")]
    [InlineData("method-types", """{"code":"METH_T1","name":"Тестова методика"}""", """{"name":"Методика 2"}""")]
    [InlineData("analyzer-types", """{"code":"TESTTYPE","name":"Test Analyzer","category":"BIOCHEM","exchType":"ASTM"}""", """{"sleepMs":200}""")]
    [InlineData("tests", """{"code":"ZZTEST","name":"Тестовий показник","unit":"од","labSectionId":"05ec0000-0000-0000-0000-000000000001","biomaterialTypeId":4,"category":"BIOCHEM"}""", """{"name":"Показник 2","decimalPlaces":1}""")]
    [InlineData("profiles", """{"code":"PROF_T1","name":"Тестовий профіль","category":"Тест","items":[{"testCode":"GLU"},{"testCode":"K"}]}""", """{"name":"Профіль 2","turnaroundHours":5}""")]
    [InlineData("reflex-rules", """{"triggerTestCode":"K","conditionOperator":">","thresholdValue":6.0,"reflexTestCode":"NA","description":"тест"}""", """{"thresholdValue":6.5}""")]
    [InlineData("organisms", """{"code":"TESTORG","latinName":"Testus organismus","kingdom":"BACTERIA"}""", """{"commonName":"Тестовий"}""")]
    [InlineData("antibiotics", """{"code":"TST","name":"Тестоміцин","groupName":"Test"}""", """{"defaultDiskContentMcg":10}""")]
    [InlineData("eucast-breakpoints", """{"organismId":9,"antibioticId":13,"micSusceptibleLe":1,"micResistantGt":2}""", """{"guidanceNotes":"оновлено"}""")]
    [InlineData("departments", """{"code":"DEP-T1","name":"Тестовий підрозділ","departmentType":"BRANCH"}""", """{"phone":"+380000000000"}""")]
    [InlineData("employees", """{"fullName":"Тестовий Співробітник","labRoles":["LAB_TECHNICIAN"],"positionName":"Лаборант"}""", """{"labRoles":["LAB_DOCTOR"]}""")]
    public async Task Dictionary_crud(string name, string createJson, string updateJson)
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var created = await Json(await admin.PostAsync($"/api/v1/lab/dictionaries/{name}", new StringContent(createJson, System.Text.Encoding.UTF8, "application/json")));
        var id = created["id"]!.ToString();
        var got = await Json(await admin.GetAsync($"/api/v1/lab/dictionaries/{name}/{id}"));
        Assert.Equal(id, got["id"]!.ToString());
        await Json(await admin.PutAsync($"/api/v1/lab/dictionaries/{name}/{id}", new StringContent(updateJson, System.Text.Encoding.UTF8, "application/json")));
        // лаборант не має права видаляти довідники → 403
        await AssertProblem(await tech.DeleteAsync($"/api/v1/lab/dictionaries/{name}/{id}"), HttpStatusCode.Forbidden);
        var deleted = await Json(await admin.DeleteAsync($"/api/v1/lab/dictionaries/{name}/{id}"));
        Assert.True(deleted["deleted"]!.GetValue<bool>() || deleted["deactivated"]!.GetValue<bool>());
        var list = await Json(await admin.GetAsync($"/api/v1/lab/dictionaries/{name}?pageSize=5"));
        Assert.True(list["total"]!.GetValue<int>() >= 0);
    }

    [Fact]
    public async Task Sample_split_creates_children_with_derived_barcodes_and_moves_tests()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var order = await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000001", profileIds = new[] { "PROF_BIOCHEM_BASE" }, testIds = new[] { "TSH" } }));
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 5.0 }));
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var split = await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/split", new { count = 2, volumeEachMl = 1.0, derivationType = "ALIQUOT", targetSectionIds = new[] { "IMMUNO" } }));
        var children = split["children"]!.AsArray();
        Assert.Equal(2, children.Count);
        Assert.Equal(barcode + "-A1", children[0]!["barcode"]!.GetValue<string>());
        Assert.Equal(barcode + "-A2", children[1]!["barcode"]!.GetValue<string>());
        Assert.Contains(split["movedTests"]!.AsArray(), m => m!["testCode"]!.GetValue<string>() == "TSH");
        Assert.Equal(2, split["labels"]!.AsArray().Count);
        var tree = await Json(await admin.GetAsync($"/api/v1/lab/samples/{barcode}/tree"));
        Assert.Equal(2, tree["root"]!["children"]!.AsArray().Count);
        var stage = await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/stage", new { stageCode = "CENTRIFUGED", note = "3000 об/хв 10 хв" }));
        Assert.Equal("CENTRIFUGED", stage["currentStage"]!.GetValue<string>());
        // рух назад заборонено
        await AssertProblem(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/stage", new { stageCode = "RECEIVED" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Journal_numbering_preview_follows_mask_and_matrix_has_shape()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var preview = await Json(await admin.PostAsJsonAsync("/api/v1/lab/sections/05ec0000-0000-0000-0000-000000000007/journal/renumber-preview", new { count = 3, at = "2026-03-05T10:00:00Z" }));
        var numbers = preview["preview"]!.AsArray().Select(p => p!["journalNumber"]!.GetValue<string>()).ToList();
        Assert.All(numbers, n => Assert.Matches(@"^S26-\d{5}$", n));
        var dayPreview = await Json(await admin.PostAsJsonAsync("/api/v1/lab/sections/05ec0000-0000-0000-0000-000000000002/journal/renumber-preview", new { count = 1, at = "2026-03-05T10:00:00Z" }));
        Assert.Matches(@"^260305/\d{3}$", dayPreview["preview"]![0]!["journalNumber"]!.GetValue<string>());
        var matrix = await Json(await admin.GetAsync("/api/v1/lab/dictionaries/order-matrix"));
        Assert.Equal(9, matrix["sections"]!.AsArray().Count);
        var col = matrix["allProfiles"]!.AsArray()[0]!;
        foreach (var key in new[] { "code", "name", "biomaterial", "tubeColor", "price", "tatHours", "isProfile", "memberTestCodes" }) Assert.NotNull(col.AsObject()[key] ?? JsonValue.Create(""));
        var fav = await Json(await admin.PutAsJsonAsync("/api/v1/lab/dictionaries/order-matrix/favorites", new[] { new { name = "Мій набір", profileIds = new[] { "PROF_CBC" }, testIds = new[] { "GLU" } } }));
        Assert.Single(fav.AsArray());
    }

    [Fact]
    public async Task Unknown_identity_user_without_profile_is_forbidden_for_mutations()
    {
        var ghost = _f.AsIdentity("no-such-identity-user");
        await AssertProblem(await ghost.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000001", testIds = new[] { "GLU" } }), HttpStatusCode.Forbidden);
    }
}

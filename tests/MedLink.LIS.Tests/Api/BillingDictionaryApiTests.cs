using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BillingDictionaryApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BillingDictionaryApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static decimal D(JsonNode? n) => n!.GetValue<decimal>();
    private static StringContent Text(string body) => new(body, Encoding.UTF8, "text/plain");
    private static MultipartFormDataContent Csv(string csv) => new() { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "registry.csv" } };

    private sealed record Tenant(string TenantId, HttpClient Admin, string PatientId);

    private async Task<Tenant> TenantAsync(string tag)
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        foreach (var (code, price) in new[] { ("BD1", 100.0), ("BD2", 60.0), ("BD3", 40.0) })
            await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = $"Показник {code} {tag}", unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Прайсова", firstName = "Тенант " + tag, birthDate = "1979-04-05", gender = "F" }));
        return new Tenant(tenant.TenantId, admin, S(patient["id"]));
    }

    [Fact]
    public async Task Negative_price_is_refused_in_items_packages_and_the_price_import()
    {
        var t = await TenantAsync("N");
        var c = t.Admin;
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-NEG", name = "Від'ємний", items = new Dictionary<string, decimal> { ["BD1"] = -10m } }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-NEG", name = "Від'ємний пакет", packages = new[] { new { code = "PK", name = "Пакет", price = -10m, members = new[] { "BD1", "BD2" } } } }), HttpStatusCode.BadRequest);
        var list = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-NEG", name = "Прайс", items = new Dictionary<string, decimal> { ["BD1"] = 90m } }));
        var id = S(list["id"]);
        await Problem(await c.PutAsJsonAsync($"{Base}/price-lists/{id}", new { code = "PL-NEG", name = "Прайс", items = new Dictionary<string, decimal> { ["BD1"] = -10m } }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "PK", name = "Пакет", price = -10m, members = new[] { "BD1", "BD2" } }), HttpStatusCode.BadRequest);
        var import = await Json(await c.PostAsync($"{Base}/price-lists/{id}/import-prices?dryRun=false", Text("code;price\nBD1;-10\n")));
        Assert.Equal(1, import["error"]!.GetValue<int>());
        Assert.Equal("ERROR", S(import["rows"]![0]!["action"]));
        Assert.Equal(new[] { 90m }, await _f.Db(db => db.PriceListItems.AsNoTracking().Where(i => i.PriceListId == id).Select(i => i.Price).ToListAsync(), t.TenantId));
    }

    [Fact]
    public async Task Payers_and_price_lists_are_deleted_when_unused_and_archived_when_used()
    {
        var t = await TenantAsync("D");
        var c = t.Admin;
        var patientPayer = await _f.Db(db => db.Payers.AsNoTracking().Where(p => p.Code == "PATIENT").Select(p => p.Id).SingleAsync(), t.TenantId);
        await Problem(await c.DeleteAsync($"{Base}/payers/{patientPayer}"), HttpStatusCode.Conflict);

        var unused = await Json(await c.PostAsJsonAsync($"{Base}/payers", new { code = "INS-FREE", name = "Без використання", kind = "INSURANCE", coveragePct = 100.0, isActive = true }));
        var del = await Json(await c.DeleteAsync($"{Base}/payers/{S(unused["id"])}"));
        Assert.True(del["deleted"]!.GetValue<bool>());
        Assert.False(await _f.Db(db => db.Payers.AnyAsync(p => p.Id == S(unused["id"])), t.TenantId));
        await Problem(await c.DeleteAsync($"{Base}/payers/{S(unused["id"])}"), HttpStatusCode.NotFound);

        var list = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-USED", name = "Прайс у роботі", items = new Dictionary<string, decimal> { ["BD1"] = 80m } }));
        var used = await Json(await c.PostAsJsonAsync($"{Base}/payers", new { code = "INS-USED", name = "У роботі", kind = "INSURANCE", priceListId = S(list["id"]), coveragePct = 100.0, isActive = true }));
        await Json(await c.PostAsJsonAsync($"{Base}/orders", new { patientId = t.PatientId, payerId = S(used["id"]), testIds = new[] { "BD1" } }));
        var archived = await Json(await c.DeleteAsync($"{Base}/payers/{S(used["id"])}"));
        Assert.False(archived["deleted"]!.GetValue<bool>());
        Assert.True(archived["deactivated"]!.GetValue<bool>());
        Assert.True(archived["dependencies"]!.GetValue<int>() >= 2);
        Assert.False((await Json(await c.GetAsync($"{Base}/payers"))).AsArray().First(p => S(p!["id"]) == S(used["id"]))!["isActive"]!.GetValue<bool>());

        var listArchived = await Json(await c.DeleteAsync($"{Base}/price-lists/{S(list["id"])}"));
        Assert.True(listArchived["deactivated"]!.GetValue<bool>());
        var free = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-FREE", name = "Вільний", items = new Dictionary<string, decimal> { ["BD2"] = 50m }, packages = new[] { new { code = "PK-F", name = "Пакет", price = 70m, members = new[] { "BD1", "BD2" } } } }));
        Assert.True((await Json(await c.DeleteAsync($"{Base}/price-lists/{S(free["id"])}")))["deleted"]!.GetValue<bool>());
        Assert.Equal(0, await _f.Db(db => db.PriceListItems.CountAsync(i => i.PriceListId == S(free["id"])), t.TenantId));
        Assert.Equal(0, await _f.Db(db => db.PricePackages.CountAsync(i => i.PriceListId == S(free["id"])), t.TenantId));
        var retail = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-RETAIL", name = "Роздрібний", isDefault = true }));
        await Problem(await c.DeleteAsync($"{Base}/price-lists/{S(retail["id"])}"), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Packages_have_their_own_create_edit_and_delete_or_archive()
    {
        var t = await TenantAsync("P");
        var c = t.Admin;
        var list = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-PK", name = "Прайс пакетів", isDefault = true }));
        var id = S(list["id"]);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "PK1", name = "Пакет", price = 120m, members = new[] { "BD1" } }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "PK1", name = "Пакет", price = 120m }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { name = "Пакет", price = 120m, members = new[] { "BD1", "BD2" } }), HttpStatusCode.BadRequest);
        var pk = await Json(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "pk1", name = "Базовий пакет", price = 120m, members = new[] { "BD1", "BD2" } }));
        Assert.Equal("PK1", S(pk["code"]));
        Assert.Equal(2, pk["members"]!.AsArray().Count);
        await Problem(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "PK1", name = "Дубль", price = 1m, members = new[] { "BD1", "BD3" } }), HttpStatusCode.Conflict);
        var upd = await Json(await c.PutAsJsonAsync($"{Base}/price-lists/{id}/packages/{S(pk["id"])}", new { price = 130m, members = new[] { "BD1", "BD2", "BD3" } }));
        Assert.Equal(130m, D(upd["price"]));
        Assert.Equal("Базовий пакет", S(upd["name"]));
        Assert.Equal(3, upd["members"]!.AsArray().Count);

        var order = await Json(await c.PostAsJsonAsync($"{Base}/orders", new { patientId = t.PatientId, testIds = new[] { "BD1", "BD2", "BD3" } }));
        var bill = await Json(await c.GetAsync($"{Base}/orders/{S(order["id"])}/billing"));
        Assert.Equal(130m, D(bill["total"]));
        var archived = await Json(await c.DeleteAsync($"{Base}/price-lists/{id}/packages/{S(pk["id"])}"));
        Assert.True(archived["deactivated"]!.GetValue<bool>());
        var pk2 = await Json(await c.PostAsJsonAsync($"{Base}/price-lists/{id}/packages", new { code = "PK2", name = "Другий", price = 50m, members = new[] { "BD2", "BD3" } }));
        Assert.True((await Json(await c.DeleteAsync($"{Base}/price-lists/{id}/packages/{S(pk2["id"])}")))["deleted"]!.GetValue<bool>());
        await Problem(await c.DeleteAsync($"{Base}/price-lists/{id}/packages/{S(pk2["id"])}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Prices_are_updated_in_bulk_from_csv_with_a_dry_run()
    {
        var t = await TenantAsync("I");
        var c = t.Admin;
        var list = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-IMP", name = "Імпорт", items = new Dictionary<string, decimal> { ["BD1"] = 90m, ["BD3"] = 30m } }));
        var id = S(list["id"]);
        var csv = "﻿code;price\nBD1;95,50\nBD2;61\nBD3;30\nBD2;70\nNOPE;10\n;5\nBD1;abc\n";
        var dry = await Json(await c.PostAsync($"{Base}/price-lists/{id}/import-prices?dryRun=true", Text(csv)));
        Assert.True(dry["dryRun"]!.GetValue<bool>());
        Assert.Equal(1, dry["update"]!.GetValue<int>());
        Assert.Equal(1, dry["create"]!.GetValue<int>());
        Assert.Equal(4, dry["skip"]!.GetValue<int>());
        Assert.Equal(1, dry["error"]!.GetValue<int>());
        Assert.Equal(0, dry["created"]!.GetValue<int>());
        Assert.Equal(90m, await _f.Db(db => db.PriceListItems.Where(i => i.PriceListId == id).Join(db.Tests, i => i.TestId, x => x.Id, (i, x) => new { x.Code, i.Price }).Where(x => x.Code == "BD1").Select(x => x.Price).SingleAsync(), t.TenantId));
        var applied = await Json(await c.PostAsync($"{Base}/price-lists/{id}/import-prices?dryRun=false", Text(csv)));
        Assert.Equal(1, applied["created"]!.GetValue<int>());
        Assert.Equal(1, applied["updated"]!.GetValue<int>());
        var prices = await _f.Db(db => db.PriceListItems.Where(i => i.PriceListId == id).Join(db.Tests, i => i.TestId, x => x.Id, (i, x) => new { x.Code, i.Price }).ToDictionaryAsync(x => x.Code, x => x.Price), t.TenantId);
        Assert.Equal(95.5m, prices["BD1"]);
        Assert.Equal(61m, prices["BD2"]);
        Assert.Equal(30m, prices["BD3"]);
        await Problem(await c.PostAsync($"{Base}/price-lists/{id}/import-prices", Text("code;cost\nBD1;1\n")), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsync($"{Base}/price-lists/{id}/import-prices", Text("code;price\n")), HttpStatusCode.BadRequest);
        var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("code;price\nBD3;33\n")), "file", "prices.csv" } };
        Assert.Equal(1, (await Json(await c.PostAsync($"{Base}/price-lists/{id}/import-prices?dryRun=false", form)))["updated"]!.GetValue<int>());
    }

    [Fact]
    public async Task Retail_price_falls_back_to_the_organization_service_price()
    {
        var t = await TenantAsync("R");
        var c = t.Admin;
        var profile = await Json(await c.PostAsJsonAsync($"{Base}/dictionaries/profiles", new { code = "PROF_BD", name = "Профіль BD", category = "Тест", items = new[] { new { testCode = "BD1" }, new { testCode = "BD2" } } }));
        var profileId = S(profile["id"]);
        var before = await Json(await c.PostAsJsonAsync($"{Base}/billing/quote", new { patientId = t.PatientId, profileIds = new[] { profileId } }));
        var serviceId = await _f.Db(async db =>
        {
            var service = new OrgOrganizationService { Caption = "Профіль BD у прайсі закладу", Price = 777m, ProfileId = profileId };
            db.OrganizationServices.Add(service);
            var p = await db.Profiles.SingleAsync(x => x.Id == profileId);
            p.OrganizationServiceId = service.Id;
            await db.SaveChangesAsync();
            return service.Id;
        }, t.TenantId);
        Assert.NotEqual(777m, D(before["total"]));
        var quote = await Json(await c.PostAsJsonAsync($"{Base}/billing/quote", new { patientId = t.PatientId, profileIds = new[] { profileId } }));
        Assert.Equal(777m, D(quote["total"]));
        var order = await Json(await c.PostAsJsonAsync($"{Base}/orders", new { patientId = t.PatientId, profileIds = new[] { profileId } }));
        Assert.Equal(777m, D((await Json(await c.GetAsync($"{Base}/orders/{S(order["id"])}/billing")))["patientAmount"]));
        var retail = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-RT", name = "Роздрібний", isDefault = true, items = new Dictionary<string, decimal> { ["PROF_BD"] = 500m } }));
        Assert.Equal(500m, D((await Json(await c.PostAsJsonAsync($"{Base}/billing/quote", new { patientId = t.PatientId, profileIds = new[] { profileId } })))["total"]));
        _ = retail; _ = serviceId;
    }

    [Fact]
    public async Task Clinics_are_created_edited_archived_and_their_registry_accepts_ukrainian_columns()
    {
        var t = await TenantAsync("C");
        var c = t.Admin;
        var list = await Json(await c.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-CL", name = "Прайс клініки", items = new Dictionary<string, decimal> { ["BD1"] = 70m, ["BD2"] = 40m } }));
        var clinic = await Json(await c.PostAsJsonAsync($"{Base}/clients", new { code = "CL-1", name = "Клініка Здоров'я", kind = "INSURANCE", organizationName = "ТОВ Здоров'я", edrpou = "12345678", contractNumber = "Д-1", contractDate = "2026-01-10", priceListId = S(list["id"]), coveragePct = 100.0, isActive = true }));
        Assert.Equal("CLINIC", S(clinic["kind"]));
        var row = (await Json(await c.GetAsync($"{Base}/clients"))).AsArray().Single(x => S(x!["id"]) == S(clinic["id"]))!;
        Assert.Equal(S(list["id"]), S(row["priceListId"]));
        Assert.Equal(100m, D(row["coveragePct"]));
        Assert.NotNull(row["contractDate"]);
        var upd = await Json(await c.PutAsJsonAsync($"{Base}/clients/{S(clinic["id"])}", new { code = "CL-1", name = "Клініка Здоров'я+", priceListId = S(list["id"]), coveragePct = 100.0, isActive = true }));
        Assert.Equal("Клініка Здоров'я+", S(upd["name"]));
        Assert.Equal("CLINIC", S(upd["kind"]));

        var csv = "﻿Прізвище;Ім’я;По батькові;Дата народження;Стать;Телефон;Номер у клініки;Лікар;Коди досліджень;Терміново\r\nШевченко;Олена;Петрівна;15.03.1985;Ж;+380501234567;К-0001;Коваль І.М.;BD1,BD2;так\r\n";
        var dry = await Json(await c.PostAsync($"{Base}/clients/{S(clinic["id"])}/registry?dryRun=true", Csv(csv)));
        Assert.Equal(1, dry["ok"]!.GetValue<int>());
        var r0 = dry["rows"]![0]!;
        Assert.Equal("Олена", S(r0["firstName"]));
        Assert.Equal("К-0001", S(r0["clinicNumber"]));
        Assert.Equal(new[] { "BD1", "BD2" }, r0["codes"]!.AsArray().Select(S).ToArray());
        Assert.True(r0["isCito"]!.GetValue<bool>());
        var created = await Json(await c.PostAsync($"{Base}/clients/{S(clinic["id"])}/registry?dryRun=false", Csv(csv)));
        Assert.Equal(1, created["ok"]!.GetValue<int>());

        var archived = await Json(await c.DeleteAsync($"{Base}/clients/{S(clinic["id"])}"));
        Assert.True(archived["deactivated"]!.GetValue<bool>());
        Assert.False((await Json(await c.GetAsync($"{Base}/clients"))).AsArray().Single(x => S(x!["id"]) == S(clinic["id"]))!["isActive"]!.GetValue<bool>());
        var empty = await Json(await c.PostAsJsonAsync($"{Base}/clients", new { code = "CL-2", name = "Нова клініка", isActive = true }));
        Assert.True((await Json(await c.DeleteAsync($"{Base}/clients/{S(empty["id"])}")))["deleted"]!.GetValue<bool>());
        var insurer = await Json(await c.PostAsJsonAsync($"{Base}/payers", new { code = "INS-X", name = "Страхова", kind = "INSURANCE", isActive = true }));
        await Problem(await c.DeleteAsync($"{Base}/clients/{S(insurer["id"])}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Billing_dictionary_rights_follow_the_roles_and_objects_stay_in_their_tenant()
    {
        foreach (var client in new[] { _f.As(DemoDataSeeder.Doctor), _f.As(DemoDataSeeder.Technician), _f.As(DemoDataSeeder.Nurse), _f.As(DemoDataSeeder.Registrar), await _f.AsNewEmployeeAsync(LabRoles.Courier) })
        {
            await Problem(await client.DeleteAsync($"{Base}/payers/UNIQA-GOLD"), HttpStatusCode.Forbidden);
            await Problem(await client.DeleteAsync($"{Base}/price-lists/RETAIL"), HttpStatusCode.Forbidden);
            await Problem(await client.PostAsJsonAsync($"{Base}/price-lists/RETAIL/packages", new { code = "X", name = "X", price = 1m, members = new[] { "GLU", "CHOL" } }), HttpStatusCode.Forbidden);
            await Problem(await client.PutAsJsonAsync($"{Base}/price-lists/RETAIL/packages/x", new { price = 1m }), HttpStatusCode.Forbidden);
            await Problem(await client.DeleteAsync($"{Base}/price-lists/RETAIL/packages/x"), HttpStatusCode.Forbidden);
            await Problem(await client.PostAsync($"{Base}/price-lists/RETAIL/import-prices", Text("code;price\nGLU;1\n")), HttpStatusCode.Forbidden);
            await Problem(await client.PostAsJsonAsync($"{Base}/clients", new { code = "X", name = "X" }), HttpStatusCode.Forbidden);
            await Problem(await client.PutAsJsonAsync($"{Base}/clients/CLINIC-ZD", new { code = "X", name = "X" }), HttpStatusCode.Forbidden);
            await Problem(await client.DeleteAsync($"{Base}/clients/CLINIC-ZD"), HttpStatusCode.Forbidden);
            await Json(await client.PostAsJsonAsync($"{Base}/billing/quote", new { patientId = "0b000000-0000-0000-0000-000000000001", testIds = new[] { "GLU" } }));
        }
        await Problem(await _f.CreateClient().PostAsJsonAsync($"{Base}/billing/quote", new { testIds = new[] { "GLU" } }), HttpStatusCode.Unauthorized);

        var a = await TenantAsync("TA");
        var b = await TenantAsync("TB");
        var list = await Json(await a.Admin.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-A", name = "Прайс А", items = new Dictionary<string, decimal> { ["BD1"] = 10m } }));
        var pk = await Json(await a.Admin.PostAsJsonAsync($"{Base}/price-lists/{S(list["id"])}/packages", new { code = "PK-A", name = "Пакет А", price = 15m, members = new[] { "BD1", "BD2" } }));
        var payer = await Json(await a.Admin.PostAsJsonAsync($"{Base}/payers", new { code = "INS-A", name = "Страхова А", kind = "INSURANCE", isActive = true }));
        var clinic = await Json(await a.Admin.PostAsJsonAsync($"{Base}/clients", new { code = "CL-A", name = "Клініка А", isActive = true }));
        await Problem(await b.Admin.DeleteAsync($"{Base}/payers/{S(payer["id"])}"), HttpStatusCode.NotFound);
        await Problem(await b.Admin.DeleteAsync($"{Base}/price-lists/{S(list["id"])}"), HttpStatusCode.NotFound);
        await Problem(await b.Admin.PostAsJsonAsync($"{Base}/price-lists/{S(list["id"])}/packages", new { code = "X", name = "X", price = 1m, members = new[] { "BD1", "BD2" } }), HttpStatusCode.NotFound);
        await Problem(await b.Admin.PutAsJsonAsync($"{Base}/price-lists/{S(list["id"])}/packages/{S(pk["id"])}", new { price = 1m }), HttpStatusCode.NotFound);
        await Problem(await b.Admin.DeleteAsync($"{Base}/price-lists/{S(list["id"])}/packages/{S(pk["id"])}"), HttpStatusCode.NotFound);
        await Problem(await b.Admin.PostAsync($"{Base}/price-lists/{S(list["id"])}/import-prices?dryRun=false", Text("code;price\nBD1;1\n")), HttpStatusCode.NotFound);
        await Problem(await b.Admin.PutAsJsonAsync($"{Base}/clients/{S(clinic["id"])}", new { code = "CL-A", name = "чужа" }), HttpStatusCode.NotFound);
        await Problem(await b.Admin.DeleteAsync($"{Base}/clients/{S(clinic["id"])}"), HttpStatusCode.NotFound);
        Assert.DoesNotContain((await Json(await b.Admin.GetAsync($"{Base}/clients"))).AsArray(), x => S(x!["id"]) == S(clinic["id"]));
        var samePk = await Json(await b.Admin.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-A", name = "Прайс Б", packages = new[] { new { code = "PK-A", name = "Пакет Б", price = 20m, members = new[] { "BD1", "BD2" } } } }));
        Assert.NotEqual(S(list["id"]), S(samePk["id"]));
        Assert.Equal(15m, await _f.Db(db => db.PricePackages.AsNoTracking().Where(p => p.Id == S(pk["id"])).Select(p => p.Price).SingleAsync(), a.TenantId));
        Assert.Equal(10m, await _f.Db(db => db.PriceListItems.AsNoTracking().Where(i => i.PriceListId == S(list["id"])).Select(i => i.Price).SingleAsync(), a.TenantId));
        Assert.True(await _f.Db(db => db.Payers.AsNoTracking().AnyAsync(p => p.Id == S(payer["id"])), a.TenantId));
    }
}

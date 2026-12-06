// RN1–RN3, E1, E2, F1 (нарада 04.12): одна модель номерів, ручний номер, зміна номера з історією, звільнені номери, «почати з номера»,
// фактичний час, страховка «не пізніше першого результату», друк; зміна приладу в роботі й перенесення черги; ВКЯ «лише попередження»;
// прийом одним скануванням із PENDING.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

public class RegistrationNumberApiTests : IClassFixture<LisApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private const string PatientId = "0b000000-0000-0000-0000-000000000003";
    private readonly LisApiFactory _f;
    public RegistrationNumberApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<string?> Code(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text)!["code"]?.GetValue<string>();
    }

    private async Task<string> JournalAsync(string code, string mask, string assignOn, string reset = "NEVER")
    {
        var j = await Json(await Admin.PostAsJsonAsync($"{Lab}/registration-journals", new { code, name = $"Журнал {code}", kind = "REFERRALS", numberMask = mask, resetPeriod = reset, assignOn }));
        Assert.Equal(assignOn, S(j["assignOn"]));
        return S(j["id"]);
    }

    private async Task<(string Id, string Barcode, string TestId)> OrderAsync(string test = "GLU")
    {
        var o = await Json(await Registrar.PostAsJsonAsync($"{Lab}/orders", new { patientId = PatientId, testIds = new[] { test } }));
        return (S(o["id"]), S(o["samples"]![0]!["barcode"]), S(o["tests"]![0]!["id"]));
    }

    private async Task<JsonNode> Manual(string journalId, string orderId, string? number, DateTime? registeredAt = null, string? reason = null, bool confirmFreed = false) =>
        await Json(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId, orderId, number, registeredAt, backdateReason = reason, confirmFreed }));

    [Fact, Trait("TZ", "RN1")]
    public async Task Manual_number_is_unique_in_journal_generator_skips_it_and_change_keeps_history()
    {
        // журнал без автоприсвоєння при створенні: номери лише вручну / за подією «взято в роботу»
        var j = await JournalAsync("T-RN-M", "M{seq4}", "WORK_STARTED");
        var a = await OrderAsync(); var b = await OrderAsync(); var c = await OrderAsync(); var d = await OrderAsync();

        var manual = await Manual(j, a.Id, "M0002");
        Assert.Equal("MANUAL", S(manual["numberSource"]));
        Assert.Equal(2, manual["sequenceValue"]!.GetValue<long>());
        Assert.Equal("NUMBER_TAKEN", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = b.Id, number = "M0002" }), HttpStatusCode.Conflict));
        Assert.Equal("NUMBER_FORMAT", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = b.Id, number = "X-1" }), (HttpStatusCode)422));
        Assert.Equal("ALREADY_NUMBERED", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = a.Id, number = "M0007" }), HttpStatusCode.Conflict));

        // генератор: 1, далі пропускає зайнятий вручну 2 → 3
        Assert.Equal("M0001", S((await Manual(j, b.Id, null))["regNumber"]));
        var cEntry = await Manual(j, c.Id, null);
        Assert.Equal("M0003", S(cEntry["regNumber"]));
        var next = await Json(await Admin.GetAsync($"{Lab}/registration-journals/{j}/next-number"));
        Assert.Equal("M0004", S(next["nextNumber"]));

        // зміна номера: причина, захист від гонки, історія було → стало
        var cId = S(cEntry["id"]);
        Assert.Equal("REASON_REQUIRED", await Code(await Tech.PutAsJsonAsync($"{Lab}/reg-entries/{cId}/number", new { newNumber = "M0010", expectedNumber = "M0003", reasonCode = "" }), (HttpStatusCode)422));
        Assert.Equal("REASON_REQUIRED", await Code(await Tech.PutAsJsonAsync($"{Lab}/reg-entries/{cId}/number", new { newNumber = "M0010", expectedNumber = "M0003", reasonCode = "OTHER" }), (HttpStatusCode)422));
        Assert.Equal("NUMBER_CONFLICT", await Code(await Tech.PutAsJsonAsync($"{Lab}/reg-entries/{cId}/number", new { newNumber = "M0010", expectedNumber = "M0099", reasonCode = "PAPER_SYNC" }), HttpStatusCode.Conflict));
        Assert.Equal("NUMBER_TAKEN", await Code(await Tech.PutAsJsonAsync($"{Lab}/reg-entries/{cId}/number", new { newNumber = "M0001", expectedNumber = "M0003", reasonCode = "PAPER_SYNC" }), HttpStatusCode.Conflict));
        var changed = await Json(await Tech.PutAsJsonAsync($"{Lab}/reg-entries/{cId}/number", new { newNumber = "M0010", expectedNumber = "M0003", reasonCode = "PAPER_SYNC" }));
        Assert.Equal("M0010", S(changed["regNumber"]));
        Assert.True(changed["numberChanged"]!.GetValue<bool>());
        var history = (await Json(await Admin.GetAsync($"{Lab}/reg-entries/{cId}/number-history"))).AsArray();
        var h = Assert.Single(history)!;
        Assert.Equal("M0003", S(h["oldNumber"]));
        Assert.Equal("M0010", S(h["newNumber"]));
        Assert.Equal("Звірка з паперовим журналом", S(h["reasonName"]));
        Assert.False(string.IsNullOrEmpty(S(h["changedByName"])));

        // старий номер звільнено: лише вручну з підтвердженням; генератор його не видає
        var check = await Json(await Admin.GetAsync($"{Lab}/registration-journals/{j}/check-number?number=M0003"));
        Assert.Equal("FREED", S(check["state"]));
        Assert.Equal("NUMBER_FREED", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = d.Id, number = "M0003" }), HttpStatusCode.Conflict));
        Assert.Equal("M0003", S((await Manual(j, d.Id, "M0003", confirmFreed: true))["regNumber"]));
        var freed = (await Json(await Admin.GetAsync($"{Lab}/registration-journals/{j}/freed-numbers"))).AsArray();
        Assert.DoesNotContain(freed, f => S(f!["number"]) == "M0003");

        // записи журналу: джерело номера й позначка зміни
        var entries = (await Json(await Admin.GetAsync($"{Lab}/registration-journal-entries?journalId={j}&pageSize=50")))["items"]!.AsArray();
        Assert.Equal(4, entries.Count);
        Assert.Contains(entries, e => S(e!["regNumber"]) == "M0010" && e["numberChanged"]!.GetValue<bool>());
    }

    [Fact, Trait("TZ", "RN1")]
    public async Task Backdated_entry_needs_reason_and_limit_start_value_annul_and_print()
    {
        var j = await JournalAsync("T-RN-B", "B-{yyyy}-{seq3}", "WORK_STARTED", "YEAR");
        await Json(await Admin.PutAsJsonAsync($"{Lab}/registration-journals/{j}", new { code = "T-RN-B", name = "Журнал T-RN-B", kind = "REFERRALS", numberMask = "B-{yyyy}-{seq3}", resetPeriod = "YEAR", assignOn = "WORK_STARTED", backdateMaxHours = 48, reuseFreed = "NEVER", isActive = true }));
        var a = await OrderAsync(); var b = await OrderAsync(); var c = await OrderAsync();

        var at = DateTime.UtcNow.AddHours(-3);
        Assert.Equal("REASON_REQUIRED", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = a.Id, registeredAt = at }), (HttpStatusCode)422));
        Assert.Equal("BACKDATE_TOO_OLD", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = a.Id, registeredAt = DateTime.UtcNow.AddHours(-49), backdateReason = "Простій" }), (HttpStatusCode)422));
        var back = await Manual(j, a.Id, null, at, "Простій ЛІС / відключення світла");
        Assert.True(back["isBackdated"]!.GetValue<bool>());
        Assert.True(Math.Abs((back["registeredAt"]!.GetValue<DateTime>().ToUniversalTime() - at).TotalSeconds) < 2);
        Assert.True(back["recordedAt"]!.GetValue<DateTime>().ToUniversalTime() > at.AddHours(2));

        // почати з номера: не нижче вже використаного
        var year = DateTime.UtcNow.Year.ToString();
        Assert.Equal("START_BELOW_USED", await Code(await Admin.PostAsJsonAsync($"{Lab}/registration-journals/{j}/start-value", new { periodKey = year, startValue = 1, reason = "Перехід з паперу" }), HttpStatusCode.Conflict));
        var start = await Json(await Admin.PostAsJsonAsync($"{Lab}/registration-journals/{j}/start-value", new { periodKey = year, startValue = 124, reason = "Перехід з паперу" }));
        Assert.Equal($"B-{year}-124", S(start["nextNumber"]));
        var bEntry = await Manual(j, b.Id, null);
        Assert.Equal($"B-{year}-124", S(bEntry["regNumber"]));

        // анулювання: номер звільнено, але при NEVER повторно не використовується; рядок лишається
        Assert.Equal("REASON_REQUIRED", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries/{S(bEntry["id"])}/annul", new { reason = "" }), (HttpStatusCode)422));
        var annulled = await Json(await Tech.PostAsJsonAsync($"{Lab}/reg-entries/{S(bEntry["id"])}/annul", new { reason = "Направлення відкликано" }));
        Assert.Equal("ANNULLED", S(annulled["status"]));
        Assert.Equal("NUMBER_FREED", await Code(await Tech.PostAsJsonAsync($"{Lab}/reg-entries", new { journalId = j, orderId = c.Id, number = $"B-{year}-124", confirmFreed = true }), HttpStatusCode.Conflict));
        var all = (await Json(await Admin.GetAsync($"{Lab}/registration-journal-entries?journalId={j}&pageSize=50")))["items"]!.AsArray();
        Assert.Contains(all, e => S(e!["status"]) == "ANNULLED" && S(e["annulReason"]) == "Направлення відкликано");

        // останні номери (сторінка «Простій») і друк PDF / Excel
        var last = (await Json(await Admin.GetAsync($"{Lab}/registration-journals/last-numbers"))).AsArray();
        Assert.Contains(last, x => S(x!["journalId"]) == j && S(x["nextNumber"]) == $"B-{year}-125");
        var pdf = await Admin.GetAsync($"{Lab}/registration-journals/{j}/print?date={DateTime.Now:yyyy-MM-dd}&shiftFromHour=0&shiftToHour=24");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var xlsx = await Admin.GetAsync($"{Lab}/registration-journals/{j}/print?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        var bytes = await xlsx.Content.ReadAsByteArrayAsync();
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(bytes, 0, 2));
        using var wb = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes));
        var text = string.Join("|", wb.Worksheets.First().CellsUsed().Select(x => x.GetString()));
        Assert.Contains("Біоматеріал", text);
        Assert.Contains("анульовано: Направлення відкликано", text);
        Assert.Contains("внесено", text);
    }

    [Fact, Trait("TZ", "RN1")]
    public async Task Section_journal_gives_one_number_per_order_and_safety_net_assigns_on_first_result()
    {
        var sectionId = await _f.InTenantAsync(db => db.Tests.AsNoTracking().Where(t => t.Code == "GLU").Select(t => t.LabSectionId).FirstAsync());
        Assert.NotNull(sectionId);

        // прийом проби: номер журналу відділення з єдиної моделі (lab_reg_journal виду SECTION), проєкція в журналі руху
        var o = await OrderAsync();
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/collect", new { checklist = new { idVerified = true } }));
        await Json(await Tech.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/receive", new { }));
        var regs = (await Json(await Admin.GetAsync($"{Lab}/orders/{o.Id}/registrations"))).AsArray();
        var sectionReg = regs.Single(r => S(r!["journalKind"]) == "SECTION")!;
        var moves = (await Json(await Admin.GetAsync($"{Lab}/orders/{o.Id}/journal-entries"))).AsArray();
        Assert.Equal(S(sectionReg["regNumber"]), S(moves.Single()!["journalNumber"]));

        var journals = (await Json(await Admin.GetAsync($"{Lab}/registration-journals?kind=SECTION&sectionId={sectionId}"))).AsArray();
        var sj = journals.Single()!;
        var sjId = S(sj["id"]);
        var put = new { code = S(sj["code"]), name = S(sj["name"]), kind = "SECTION", labSectionId = sectionId, numberMask = S(sj["numberMask"]), resetPeriod = S(sj["resetPeriod"]), isActive = true, assignOn = "WORK_STARTED" };
        await Json(await Admin.PutAsJsonAsync($"{Lab}/registration-journals/{sjId}", put));
        try
        {
            // присвоєння «при взятті в роботу»: прийом номер не дає, перший результат — дає (страховка)
            var p = await OrderAsync();
            await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Lab}/samples/{p.Barcode}/collect", new { checklist = new { idVerified = true } }));
            await Json(await Tech.PostAsJsonAsync($"{Lab}/samples/{p.Barcode}/receive", new { }));
            Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Lab}/orders/{p.Id}/registrations"))).AsArray(), r => S(r!["journalId"]) == sjId);
            Assert.Equal("", S((await Json(await Admin.GetAsync($"{Lab}/orders/{p.Id}/journal-entries"))).AsArray().Single()!["journalNumber"]));
            await Json(await Tech.PutAsJsonAsync($"{Lab}/results/{p.TestId}", new { numericValue = 5.1 }));
            var reg = (await Json(await Admin.GetAsync($"{Lab}/orders/{p.Id}/registrations"))).AsArray().Single(r => S(r!["journalId"]) == sjId)!;
            Assert.Equal("AUTO_ON_RESULT", S(reg["source"]));
            Assert.Equal(S(reg["regNumber"]), S((await Json(await Admin.GetAsync($"{Lab}/orders/{p.Id}/journal-entries"))).AsArray().Single()!["journalNumber"]));

            // направлення скасовано до присвоєння — номер не витрачено; скасування після — номер анульовано
            var q = await OrderAsync();
            await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{q.Id}/cancel", new { reason = "Помилкове направлення" }));
            Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Lab}/orders/{q.Id}/registrations"))).AsArray(), r => S(r!["journalId"]) == sjId);
        }
        finally
        {
            await Json(await Admin.PutAsJsonAsync($"{Lab}/registration-journals/{sjId}", new { put.code, put.name, put.kind, put.labSectionId, put.numberMask, put.resetPeriod, put.isActive, assignOn = "SAMPLE_RECEIVED" }));
        }
    }

    [Fact, Trait("TZ", "RN1")]
    public async Task Referrals_journal_assign_on_distribution_numbers_orders_routed_at_creation()
    {
        var j = await JournalAsync("T-RN-D", "D{seq3}", "DISTRIBUTED");
        var o = await OrderAsync();
        var reg = (await Json(await Admin.GetAsync($"{Lab}/orders/{o.Id}/registrations"))).AsArray().Single(r => S(r!["journalId"]) == j)!;
        Assert.Equal("D001", S(reg["regNumber"]));
        Assert.Equal("AUTO", S(reg["source"]));
    }

    [Fact, Trait("TZ", "E1")]
    public async Task Analyzer_change_for_test_in_work_and_queue_move_to_any_active_analyzer()
    {
        var o = await OrderAsync();
        var cand = await Json(await Tech.GetAsync($"{Lab}/order-tests/{o.TestId}/analyzer-candidates"));
        var current = cand["currentAnalyzerId"]?.GetValue<string>();
        Assert.NotNull(current);
        await _f.InTenantAsync(async db => { var t = await db.OrderTests.FirstAsync(x => x.Id == o.TestId); t.Status = "IN_ANALYSIS"; await db.SaveChangesAsync(); return 0; });

        // інший активний прилад поза відповідністю: без allowAny — 400, з allowAny і причиною — показник повертається в чергу нового приладу
        var other = cand["others"]!.AsArray().First(a => S(a!["analyzerId"]) != current)!;
        var otherId = S(other["analyzerId"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Tech.PutAsJsonAsync($"{Lab}/order-tests/{o.TestId}/analyzer", new { analyzerId = otherId, reason = "Прилад зламався" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Tech.PutAsJsonAsync($"{Lab}/order-tests/{o.TestId}/analyzer", new { analyzerId = otherId, allowAny = true })).StatusCode);
        var moved = await Json(await Tech.PutAsJsonAsync($"{Lab}/order-tests/{o.TestId}/analyzer", new { analyzerId = otherId, reason = "Прилад зламався", allowAny = true }));
        Assert.Equal(otherId, S(moved["analyzerId"]));
        var status = await _f.InTenantAsync(db => db.OrderTests.AsNoTracking().Where(x => x.Id == o.TestId).Select(x => x.Status).FirstAsync());
        Assert.Equal("PENDING", status);
        var log = (await Json(await Tech.GetAsync($"{Lab}/routing/log?orderTestId={o.TestId}"))).AsArray();
        Assert.Contains(log, l => S(l!["reason"]) == "Прилад зламався");

        // «Перенести чергу…»: позначені рядки на вибраний прилад, причина обов'язкова
        Assert.Equal(HttpStatusCode.BadRequest, (await Tech.PostAsJsonAsync($"{Lab}/analyzers/{otherId}/move-queue", new { targetAnalyzerId = current, orderTestIds = new[] { o.TestId } })).StatusCode);
        var q = await Json(await Tech.PostAsJsonAsync($"{Lab}/analyzers/{otherId}/move-queue", new { targetAnalyzerId = current, reason = "Прилад відремонтовано", orderTestIds = new[] { o.TestId }, allowAny = true }));
        Assert.Single(q["moved"]!.AsArray());
        Assert.Equal(current, await _f.InTenantAsync(db => db.OrderTests.AsNoTracking().Where(x => x.Id == o.TestId).Select(x => x.AssignedAnalyzerId).FirstAsync()));
    }

    [Fact, Trait("TZ", "E2")]
    public async Task Qc_warn_mode_creates_warning_without_block_and_no_queue_transfer()
    {
        var analyzerId = await _f.InTenantAsync(db => db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.MindrayCode).Select(a => a.Id).FirstAsync());
        var settings = await Json(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { qcEnforcementMode = "WARN" }));
        Assert.Equal("WARN", S(settings["qcEnforcementMode"]));
        Assert.False(settings["qcRerouteOnFail"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { qcEnforcementMode = "LOCK" })).StatusCode);
        try
        {
            var testCode = "QW" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var material = await Json(await Admin.PostAsJsonAsync($"{Lab}/qc/materials", new
            {
                analyzerId, name = "Контроль QW", level = "LEVEL_2_NORMAL", lotNumber = "LOT-" + testCode, expiryDate = DateTime.UtcNow.AddMonths(6),
                targets = new[] { new { testCode, targetMean = 10.0, targetSd = 1.0 } }
            }));
            var qc = await Json(await Tech.PostAsJsonAsync($"{Lab}/qc/results", new { qcMaterialId = S(material["id"]), testCode, measuredValue = 14.0 }));
            Assert.True(qc["isRejection"]!.GetValue<bool>());
            var lockoutId = S(qc["lockoutId"]);
            var mode = await _f.InTenantAsync(db => db.Lockouts.AsNoTracking().Where(l => l.Id == lockoutId).Select(l => l.Mode).FirstAsync());
            Assert.Equal("WARN", mode);
            await Json(await Admin.PostAsJsonAsync($"{Lab}/qc/lockouts/{lockoutId}/resolve", new { cause = "Калібрування", action = "Повторний контроль", comment = "Повторний контроль у межах" }));
        }
        finally { await Json(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { qcEnforcementMode = "BLOCK" })); }
    }

    [Fact, Trait("TZ", "F1")]
    public async Task Reception_with_single_scan_from_pending_when_enabled()
    {
        var o = await OrderAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await Tech.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/receive", new { })).StatusCode);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { receiveAllowsUncollected = true, skipReceptionSources = "INPATIENT, НЕВІДОМЕ" }));
        try
        {
            var received = await Json(await Tech.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/receive", new { }));
            Assert.Equal("RECEIVED", S(received["status"]));
            Assert.NotNull(received["collectedAt"]);
            var s = await Json(await Admin.GetAsync($"{Lab}/settings/lab"));
            Assert.Equal("INPATIENT", S(s["skipReceptionSources"]));
        }
        finally { await Json(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { receiveAllowsUncollected = false, skipReceptionSources = "" })); }
    }
}

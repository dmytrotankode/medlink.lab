// Якість (пакет 3.1): журнал невідповідностей і коригувальних дій CAPA (FR-GAP-034, ISO 15189 §7.5, §8.7) — ручна реєстрація, переходи стану,
// дії з відповідальними й строками, нагадування, звіт для аналізу керівництвом, автоматична реєстрація з відбраковки й блокування приладу за ВКЯ;
// конфіденційні й анонімні (кодовані) дослідження (FR-GAP-004) — приховування значень і ПІБ без права, бланк, видача за кодом і PIN,
// портал пацієнта, сповіщення; журнал доступу до результатів (FR-GAP-005, 004.6).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class QualityWaveApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Base = "/api/v1/lab/nonconformities";
    private readonly LisApiFactory _f;
    public QualityWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);

    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"очікувано {(int)status}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        if (code != null) Assert.Contains($"\"code\":\"{code}\"", text.Replace(" ", ""));
    }

    private Task<HttpResponseMessage> Transition(HttpClient c, string id, object body) => c.PostAsJsonAsync($"{Base}/{id}/transition", body);

    private Task<string> MindrayAsync() => _f.InTenantAsync(db => db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.MindrayCode).Select(a => a.Id).FirstAsync());

    private async Task<List<JsonNode>> BySourceRefAsync(string source, string? sampleId = null, string? lockoutId = null)
    {
        var list = await Json(await Admin.GetAsync($"{Base}?source={source}&pageSize=500"));
        return list["items"]!.AsArray().Select(x => x!)
            .Where(x => (sampleId == null || x["sampleId"]?.GetValue<string>() == sampleId) && (lockoutId == null || x["lockoutId"]?.GetValue<string>() == lockoutId)).ToList();
    }

    private async Task<string> NewNcAsync()
    {
        var created = await Json(await Tech.PostAsJsonAsync(Base, new
        {
            stage = "ANALYTICAL", severity = "MEDIUM", source = "EQUIPMENT", description = "Відхилення температури реагентного блока " + Guid.NewGuid().ToString("N")[..6],
            category = "EQUIPMENT", processStep = "TESTING", recurrenceRisk = "LOW"
        }));
        return S(created["item"]!["id"]);
    }

    /// <summary>Новий показник ручного введення; прапорці конфіденційності — у довіднику.</summary>
    private async Task<string> NewTestAsync(bool confidential = false, bool externalAllowed = false)
    {
        var code = await LabFlow.NewCustomTest(_f, manual: true);
        if (confidential || externalAllowed)
            await _f.InTenantAsync(async db =>
            {
                var t = await db.Tests.FirstAsync(x => x.Code == code);
                t.IsConfidential = confidential; t.ConfidentialExternalAllowed = externalAllowed;
                return await db.SaveChangesAsync();
            });
        return code;
    }

    private async Task ReleaseAsync(FlowOrder o, double value, params string[] codes)
    {
        foreach (var c in codes) await LabFlow.Enter(_f, DemoDataSeeder.Technician, o, c, value);
        foreach (var c in codes) await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(c)}/verify", new { }));
        Assert.Equal("RELEASED", S((await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { })))["status"]));
    }

    /// <summary>Анонімне (кодоване) замовлення на наявного пацієнта з прийнятими пробірками: код і одноразовий PIN із відповіді.</summary>
    private async Task<(FlowOrder Order, string Code, string Pin)> AnonymousOrderAsync(string test)
    {
        var patientId = await LabFlow.NewPatient(_f);
        var created = await Json(await Admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            patientId, isAnonymous = true, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), testIds = new[] { test }
        }));
        var id = S(created["id"]);
        var pin = S(created["anonymousPin"]);
        Assert.Matches("^[0-9]{6}$", pin);
        foreach (var s in created["samples"]!.AsArray())
        {
            await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{S(s!["barcode"])}/collect", new { volumeMl = 4.0 }));
            await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await Admin.GetAsync($"{Lab}/orders/{id}"));
        var order = new FlowOrder(id, patientId, created["samples"]!.AsArray().Select(s => S(s!["barcode"])).ToList(),
            detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"])));
        return (order, S(created["anonymousCode"]), pin);
    }

    // ------------------------------------------------------------------ невідповідності і CAPA

    [Fact, Trait("TZ", "FR-GAP-034")]
    public async Task Manual_nonconformity_goes_through_capa_cycle_with_validated_transitions()
    {
        var analyzerId = await MindrayAsync();
        var created = await Json(await Tech.PostAsJsonAsync(Base, new
        {
            stage = "ANALYTICAL", severity = "HIGH", source = "EQUIPMENT", description = "Термостат аналізатора показує 39 °C замість 37 °C",
            immediateCorrection = "Серію зупинено, проби перенесено на резервний прилад", analyzerId
        }));
        var item = created["item"]!;
        var id = S(item["id"]);
        Assert.StartsWith("NC-", S(item["number"]));
        Assert.Equal("OPEN", S(item["status"]));
        Assert.Equal(DemoDataSeeder.Technician, S(item["detectedById"]));
        Assert.NotNull(item["dueDate"]);
        Assert.False(item["isAutomatic"]!.GetValue<bool>());

        // лаборант не аналізує причини й не змінює стан
        await Problem(await Tech.PutAsJsonAsync($"{Base}/{id}", new { rootCause = "x" }), HttpStatusCode.Forbidden);
        await Problem(await Transition(Tech, id, new { to = "IN_PROGRESS" }), HttpStatusCode.Forbidden);
        // недозволений перехід — 409; невідомий стан і ACTION_TAKEN без опису дії — 400
        await Problem(await Transition(Doctor, id, new { to = "VERIFIED_EFFECTIVE", effectivenessNote = "ок" }), HttpStatusCode.Conflict, "NC_TRANSITION_NOT_ALLOWED");
        await Problem(await Transition(Doctor, id, new { to = "DONE" }), HttpStatusCode.BadRequest);
        await Problem(await Transition(Doctor, id, new { to = "ACTION_TAKEN" }), HttpStatusCode.BadRequest);

        Assert.Equal("IN_PROGRESS", S((await Json(await Transition(Doctor, id, new { to = "IN_PROGRESS", comment = "Беру в роботу" })))["item"]!["status"]));
        var updated = await Json(await Doctor.PutAsJsonAsync($"{Base}/{id}", new { rootCause = "Несправний датчик температури", correctiveAction = "Замінено датчик", responsibleId = DemoDataSeeder.Doctor }));
        Assert.Equal("Несправний датчик температури", S(updated["item"]!["rootCause"]));
        Assert.Equal("ACTION_TAKEN", S((await Json(await Transition(Doctor, id, new { to = "ACTION_TAKEN" })))["item"]!["status"]));

        // закрити перевіркою результативності — лише завідувач (NonconformityClose); висновок обов'язковий
        await Problem(await Transition(Doctor, id, new { to = "VERIFIED_EFFECTIVE", effectivenessNote = "ок" }), HttpStatusCode.Forbidden);
        await Problem(await Transition(Admin, id, new { to = "VERIFIED_EFFECTIVE" }), HttpStatusCode.BadRequest);
        var ineffective = await Json(await Transition(Doctor, id, new { to = "CLOSED_INEFFECTIVE", effectivenessNote = "Відхилення повторилось" }));
        Assert.Equal("CLOSED_INEFFECTIVE", S(ineffective["item"]!["status"]));
        await Problem(await Doctor.PutAsJsonAsync($"{Base}/{id}", new { rootCause = "інше" }), HttpStatusCode.Conflict, "NC_CLOSED");
        var reopened = await Json(await Transition(Doctor, id, new { to = "IN_PROGRESS", comment = "Замінити плату керування" }));
        Assert.Equal("IN_PROGRESS", S(reopened["item"]!["status"]));
        await Json(await Transition(Doctor, id, new { to = "ACTION_TAKEN", correctiveAction = "Замінено плату керування" }));
        var verified = await Json(await Transition(Admin, id, new { to = "VERIFIED_EFFECTIVE", effectivenessNote = "Місяць без відхилень" }));
        Assert.Equal("VERIFIED_EFFECTIVE", S(verified["item"]!["status"]));
        Assert.Equal(DemoDataSeeder.Admin, S(verified["item"]!["verifiedById"]));
        Assert.Contains(verified["history"]!.AsArray(), h => S(h!["action"]) == "NC_TRANSITION");

        // скасування — лише з причиною; автоматичне джерело вручну не обирається; етап обов'язковий
        var other = S((await Json(await Doctor.PostAsJsonAsync(Base, new { stage = "MANAGEMENT", description = "Помилково зареєстровано" })))["item"]!["id"]);
        await Problem(await Transition(Doctor, other, new { to = "CANCELLED" }), HttpStatusCode.BadRequest);
        Assert.Equal("CANCELLED", S((await Json(await Transition(Doctor, other, new { to = "CANCELLED", comment = "Дублікат" })))["item"]!["status"]));
        await Problem(await Tech.PostAsJsonAsync(Base, new { stage = "PREANALYTICAL", source = "SAMPLE_REJECTION", description = "x" }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync(Base, new { description = "x" }), HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TZ", "FR-GAP-034")]
    public async Task Overdue_filter_search_and_summary_counters()
    {
        var marker = "Скарга-" + Guid.NewGuid().ToString("N")[..8];
        var overdue = await Json(await Doctor.PostAsJsonAsync(Base, new { stage = "POSTANALYTICAL", source = "COMPLAINT", severity = "LOW", description = $"{marker}: бланк видано із запізненням", dueDate = DateTime.UtcNow.Date.AddDays(-3), detectedAt = DateTime.UtcNow.AddDays(-10) }));
        var overdueId = S(overdue["item"]!["id"]);
        Assert.True(overdue["item"]!["isOverdue"]!.GetValue<bool>());
        Assert.Equal(1, (await Json(await Tech.GetAsync($"{Base}?search={marker}")))["total"]!.GetValue<int>());
        var late = await Json(await Tech.GetAsync($"{Base}?overdue=true&source=COMPLAINT&pageSize=500"));
        Assert.Contains(late["items"]!.AsArray(), x => S(x!["id"]) == overdueId);
        var summary = await Json(await Tech.GetAsync($"{Base}/summary"));
        Assert.True(summary["overdue"]!.GetValue<int>() >= 1);
        await Json(await Transition(Doctor, overdueId, new { to = "CANCELLED", comment = "Тестовий запис" }));
        var after = await Json(await Tech.GetAsync($"{Base}?overdue=true&source=COMPLAINT&pageSize=500"));
        Assert.DoesNotContain(after["items"]!.AsArray(), x => S(x!["id"]) == overdueId);
    }

    [Fact, Trait("TZ", "FR-GAP-034.4")]
    public async Task Capa_actions_block_action_taken_until_done_and_evidence_is_stored()
    {
        var id = await NewNcAsync();
        await Json(await Transition(Doctor, id, new { to = "IN_PROGRESS" }));
        await Json(await Doctor.PutAsJsonAsync($"{Base}/{id}", new { rootCause = "Знос ущільнювача", analysisMethod = "FIVE_WHYS" }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/{id}/actions", new { description = "Замінити ущільнювач", responsibleId = DemoDataSeeder.Technician, dueDate = DateTime.UtcNow.AddDays(3) }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/{id}/actions", new { description = "Щоденний контроль температури", responsibleId = DemoDataSeeder.Doctor }));
        var actions = (await Json(await Doctor.GetAsync($"{Base}/{id}")))["actions"]!.AsArray();
        Assert.Equal(new[] { 1, 2 }, actions.Select(x => x!["no"]!.GetValue<int>()).ToArray());

        // є заплановані дії — «виконано» не можна
        await Problem(await Transition(Doctor, id, new { to = "ACTION_TAKEN" }), HttpStatusCode.Conflict, "CAPA_ACTIONS_OPEN");
        var mine = await Json(await Tech.GetAsync($"{Base}/my-actions"));
        Assert.Contains(mine["items"]!.AsArray(), x => S(x!["nonconformityId"]) == id);
        Assert.True((await Json(await Tech.GetAsync($"{Base}/badge")))["myOpenActions"]!.GetValue<int>() >= 1);

        // відповідальний позначає власну дію виконаною; чужу — ні; скасування — з причиною
        var first = S(actions[0]!["id"]); var second = S(actions[1]!["id"]);
        Assert.Equal("DONE", S((await Json(await Tech.PutAsJsonAsync($"{Base}/{id}/actions/{first}", new { status = "DONE", comment = "Замінено" })))["actions"]!.AsArray()[0]!["status"]));
        await Problem(await Tech.PutAsJsonAsync($"{Base}/{id}/actions/{second}", new { status = "DONE" }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PutAsJsonAsync($"{Base}/{id}/actions/{second}", new { status = "CANCELLED" }), HttpStatusCode.BadRequest);
        await Json(await Doctor.PutAsJsonAsync($"{Base}/{id}/actions/{second}", new { status = "CANCELLED", comment = "Контроль уже введено" }));

        var form = new MultipartFormDataContent { { new ByteArrayContent(new byte[] { 1, 2, 3, 4 }) { Headers = { ContentType = new("image/png") } }, "file", "proof.png" } };
        Assert.True((await Json(await Tech.PostAsync($"{Base}/{id}/actions/{first}/evidence", form)))["actions"]!.AsArray()[0]!["hasEvidence"]!.GetValue<bool>());
        Assert.Equal(4, (await Tech.GetByteArrayAsync($"{Base}/{id}/actions/{first}/evidence")).Length);
        Assert.Equal("ACTION_TAKEN", S((await Json(await Transition(Doctor, id, new { to = "ACTION_TAKEN" })))["item"]!["status"]));

        // відповідальний за якість (налаштування) закриває без права NonconformityClose
        await Problem(await Transition(Doctor, id, new { to = "VERIFIED_EFFECTIVE", effectivenessNote = "Без відхилень" }), HttpStatusCode.Forbidden);
        try
        {
            Assert.Equal(DemoDataSeeder.Doctor, S((await Json(await Admin.PutAsJsonAsync($"{Base}/settings", new { qualityManagerId = DemoDataSeeder.Doctor })))["qualityManagerId"]));
            Assert.Equal("VERIFIED_EFFECTIVE", S((await Json(await Transition(Doctor, id, new { to = "VERIFIED_EFFECTIVE", effectivenessNote = "Без відхилень" })))["item"]!["status"]));
        }
        finally { await Admin.PutAsJsonAsync($"{Base}/settings", new { qualityManagerId = "" }); }
    }

    [Fact, Trait("TZ", "FR-GAP-034.7")]
    public async Task Reminders_are_queued_once_and_review_report_exports()
    {
        var id = await NewNcAsync();
        await Json(await Doctor.PostAsJsonAsync($"{Base}/{id}/actions", new { description = "Перевірити журнал температур", responsibleId = DemoDataSeeder.Technician, dueDate = DateTime.UtcNow.AddHours(10) }));
        await Problem(await Tech.PostAsync($"{Base}/reminders/run", null), HttpStatusCode.Forbidden);
        Assert.True((await Json(await Admin.PostAsync($"{Base}/reminders/run", null)))["queued"]!.GetValue<int>() >= 1);
        Assert.Equal(0, (await Json(await Admin.PostAsync($"{Base}/reminders/run", null)))["queued"]!.GetValue<int>());

        var json = await Json(await Admin.GetAsync($"{Base}/review-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}"));
        Assert.NotEmpty(json["rows"]!.AsArray());
        foreach (var fmt in new[] { "xlsx", "pdf" })
        {
            var r = await Admin.GetAsync($"{Base}/review-report?format={fmt}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.True((await r.Content.ReadAsByteArrayAsync()).Length > 100, fmt);
        }
    }

    [Fact, Trait("TZ", "FR-GAP-034.2")]
    public async Task Sample_rejection_registers_one_preanalytical_nonconformity()
    {
        var o = await LabFlow.ReceivedOrder(_f, new[] { "GLU" });
        var rej = await Json(await Tech.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/reject", new { reason = "Гемоліз ++" }));
        var ncId = S(rej["nonconformityId"]);
        Assert.StartsWith("NC-", S(rej["nonconformityNumber"]));
        var nc = (await Json(await Doctor.GetAsync($"{Base}/{ncId}")))["item"]!;
        Assert.Equal("SAMPLE_REJECTION", S(nc["source"]));
        Assert.Equal("PREANALYTICAL", S(nc["stage"]));
        Assert.Equal(o.OrderId, S(nc["orderId"]));
        Assert.True(nc["isAutomatic"]!.GetValue<bool>());
        var sampleId = S(nc["sampleId"]);

        // повторна реєстрація тієї самої відбраковки нічого не додає
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<NonconformityService>();
            await db.RunAsTenantAsync(_f.TenantId, async () =>
            {
                var sample = await db.Samples.Include(s => s.Order).FirstAsync(s => s.Id == sampleId);
                Assert.Null(await svc.RegisterSampleRejectionAsync(sample, "Гемоліз ++", null));
                await db.SaveChangesAsync();
            });
        }
        Assert.Single(await BySourceRefAsync("SAMPLE_REJECTION", sampleId: sampleId));
    }

    [Fact, Trait("TZ", "FR-GAP-034.2")]
    public async Task Qc_lockout_registers_one_analytical_nonconformity_per_lockout()
    {
        var analyzerId = await MindrayAsync();
        var testCode = "NC" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var material = await Json(await Admin.PostAsJsonAsync($"{Lab}/qc/materials", new
        {
            analyzerId, name = "Контроль NC", level = "LEVEL_2_NORMAL", lotNumber = "LOT-" + testCode, expiryDate = DateTime.UtcNow.AddMonths(6),
            targets = new[] { new { testCode, targetMean = 10.0, targetSd = 1.0 } }
        }));
        var materialId = S(material["id"]);
        string? lockoutId = null;
        try
        {
            var qc = await Json(await Tech.PostAsJsonAsync($"{Lab}/qc/results", new { qcMaterialId = materialId, testCode, measuredValue = 14.0 }));
            Assert.True(qc["lockoutEnforced"]!.GetValue<bool>());
            lockoutId = S(qc["lockoutId"]);
            var nc = Assert.Single(await BySourceRefAsync("QC_LOCKOUT", lockoutId: lockoutId));
            Assert.Equal("ANALYTICAL", S(nc["stage"]));
            Assert.Equal(analyzerId, S(nc["analyzerId"]));
            // ще одна точка поза межами — те саме блокування, без нової невідповідності
            var qc2 = await Json(await Tech.PostAsJsonAsync($"{Lab}/qc/results", new { qcMaterialId = materialId, testCode, measuredValue = 14.5 }));
            Assert.Equal(lockoutId, S(qc2["lockoutId"]));
            Assert.Single(await BySourceRefAsync("QC_LOCKOUT", lockoutId: lockoutId));
            // ручне блокування теж реєструється
            var manual = await Json(await Doctor.PostAsJsonAsync($"{Lab}/qc/lockouts", new { analyzerId, testCode = testCode + "M", reason = "Підозра на забруднення кювети" }));
            var manualId = S(manual["id"]);
            Assert.Contains("Підозра на забруднення кювети", S(Assert.Single(await BySourceRefAsync("QC_LOCKOUT", lockoutId: manualId))["description"]));
            await Json(await Doctor.PostAsJsonAsync($"{Lab}/qc/lockouts/{manualId}/resolve", new { cause = "Забруднена кювета", action = "Кювету замінено" }));
        }
        finally
        {
            if (lockoutId != null)
                await Doctor.PostAsJsonAsync($"{Lab}/qc/lockouts/{lockoutId}/resolve", new { cause = "Тест", action = "Повторний контроль у нормі" });
        }
    }

    [Fact, Trait("TZ", "FR-GAP-034")]
    public async Task Registrar_courier_and_nurse_have_no_access_and_other_organization_sees_nothing()
    {
        foreach (var employee in new[] { DemoDataSeeder.Registrar, DemoDataSeeder.Courier, DemoDataSeeder.Nurse })
        {
            var c = _f.As(employee);
            await Problem(await c.GetAsync(Base), HttpStatusCode.Forbidden);
            await Problem(await c.PostAsJsonAsync(Base, new { stage = "ANALYTICAL", description = "Спроба" }), HttpStatusCode.Forbidden);
        }
        Assert.Equal(HttpStatusCode.OK, (await Tech.GetAsync(Base)).StatusCode);
        await Problem(await Doctor.GetAsync($"{Base}/{Guid.NewGuid()}"), HttpStatusCode.NotFound);

        var id = S((await Json(await Doctor.PostAsJsonAsync(Base, new { stage = "ANALYTICAL", description = "Невідповідність організації A" })))["item"]!["id"]);
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync($"{Base}/{id}"), HttpStatusCode.NotFound);
        await Problem(await Transition(adminB, id, new { to = "IN_PROGRESS" }), HttpStatusCode.NotFound);
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}?pageSize=500")))["items"]!.AsArray(), x => S(x!["id"]) == id);
        // нумерація журналу — своя в кожній організації
        Assert.EndsWith("-00001", S((await Json(await adminB.PostAsJsonAsync(Base, new { stage = "MANAGEMENT", description = "Перший запис B" })))["item"]!["number"]));
    }

    // ------------------------------------------------------------------ конфіденційні й анонімні дослідження

    [Fact, Trait("TZ", "FR-GAP-004")]
    public async Task Confidential_value_is_hidden_without_right_and_printed_only_on_explicit_request()
    {
        var secret = await NewTestAsync(confidential: true);
        var o = await LabFlow.ReceivedOrder(_f, new[] { secret });
        await ReleaseAsync(o, 73.4, secret);

        // лаборант (без ConfidentialResultsRead): значення, норма й прапорець приховані
        var techTest = (await Json(await Tech.GetAsync($"{Lab}/orders/{o.OrderId}")))["tests"]!.AsArray().Single(t => S(t!["testCode"]) == secret)!;
        Assert.True(techTest["isConfidential"]!.GetValue<bool>());
        Assert.True(techTest["resultMasked"]!.GetValue<bool>());
        Assert.Equal(ConfidentialPolicy.Masked, S(techTest["result"]!["displayValue"]));
        var row = (await Json(await Tech.GetAsync($"{Lab}/worklist?orderId={o.OrderId}&testCode={secret}")))["items"]!.AsArray().Single()!;
        Assert.True(row["valueMasked"]!.GetValue<bool>());
        Assert.Null(row["numericValue"]);

        // лікар-лаборант бачить значення; перегляд — у журналі доступу
        var docTest = (await Json(await Doctor.GetAsync($"{Lab}/orders/{o.OrderId}")))["tests"]!.AsArray().Single(t => S(t!["testCode"]) == secret)!;
        Assert.False(docTest["resultMasked"]!.GetValue<bool>());
        Assert.Matches("73[.,]4", S(docTest["result"]!["displayValue"]));

        // бланк: за замовчуванням — «видається особисто»; значення лише на явний запит із правом
        var masked = await Doctor.GetStringAsync($"{Lab}/orders/{o.OrderId}/report");
        Assert.DoesNotMatch(new Regex("73[.,]4"), masked);
        Assert.Contains(ConfidentialPolicy.ReportMessage, masked);
        Assert.Matches("73[.,]4", await Doctor.GetStringAsync($"{Lab}/orders/{o.OrderId}/report?includeConfidential=true"));
        await Problem(await Tech.GetAsync($"{Lab}/orders/{o.OrderId}/report?includeConfidential=true"), HttpStatusCode.Forbidden);
        Assert.DoesNotMatch(new Regex("73[.,]4"), await Tech.GetStringAsync($"{Lab}/orders/{o.OrderId}/report"));

        // журнал доступу: перегляд і друк конфіденційного; лише з правом ResultAccessLogRead
        await Problem(await Doctor.GetAsync($"{Lab}/result-access-log?orderId={o.OrderId}"), HttpStatusCode.Forbidden);
        var log = await Json(await Admin.GetAsync($"{Lab}/result-access-log?orderId={o.OrderId}&from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}"));
        var actions = log["rows"]!.AsArray().Select(r => S(r!["actionCode"])).ToList();
        Assert.Contains(ResultAccessActions.View, actions);
        Assert.Contains(ResultAccessActions.Print, actions);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Lab}/result-access-log?orderId={o.OrderId}&format=xlsx")).StatusCode);

        // список замовлень позначає конфіденційне замовлення; портал пацієнта не показує значення й динаміку
        var list = await Json(await Registrar.GetAsync($"{Lab}/orders?patientId={o.PatientId}&pageSize=50"));
        Assert.True(list["items"]!.AsArray().Single(x => S(x!["id"]) == o.OrderId)!["hasConfidential"]!.GetValue<bool>());
        var portal = await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders/{o.OrderId}"));
        Assert.All(portal["tests"]!.AsArray().Where(t => S(t!["testCode"]) == secret), t => Assert.Equal(ConfidentialPolicy.PatientMessage, S(t!["value"])));
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{secret}"))).AsArray());
    }

    [Fact, Trait("TZ", "FR-GAP-004.5")]
    public async Task Anonymous_order_shows_only_code_and_is_issued_by_code_and_pin_with_lockout()
    {
        var test = await NewTestAsync();
        var (order, code, pin) = await AnonymousOrderAsync(test);
        Assert.Matches("^A-[0-9]{2}-[0-9]{5}$", code);

        // реєстратор (без права) бачить лише код; пацієнтський портал анонімне замовлення не показує
        var reg = await Json(await Registrar.GetAsync($"{Lab}/orders/{order.OrderId}"));
        Assert.True(reg["patientMasked"]!.GetValue<bool>());
        Assert.StartsWith("Анонімно", S(reg["patient"]!["fullName"]));
        Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Lab}/portal/{order.PatientId}/orders"))).AsArray(), x => S(x!["id"]) == order.OrderId);
        var hash = await _f.InTenantAsync(db => db.Orders.AsNoTracking().Where(o => o.Id == order.OrderId).Select(o => o.AnonymousPinHash).SingleAsync());
        Assert.DoesNotContain(pin, hash!);

        // до видачі результату — «не готово»
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin }), HttpStatusCode.Conflict, "NOT_READY");
        await ReleaseAsync(order, 64.6, test);
        // бланк для персоналу — з кодом замість ПІБ
        Assert.Contains(code, await Doctor.GetStringAsync($"{Lab}/orders/{order.OrderId}/report?includeConfidential=true"));

        for (var i = 1; i <= 4; i++)
            await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin = "000000" }), HttpStatusCode.Conflict, "PIN_INVALID");
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin = "000000" }), HttpStatusCode.Conflict, "PIN_LOCKED");
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin }), HttpStatusCode.Conflict, "PIN_LOCKED");
        Assert.True((await Json(await Admin.GetAsync($"{Lab}/orders/{order.OrderId}")))["anonymousPinLocked"]!.GetValue<bool>());

        // розблокування — лише з правом ConfidentialResultsRead: новий PIN, старий недійсний, новий — одноразовий
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/orders/{order.OrderId}/anonymous-pin/reset", new { reason = "x" }), HttpStatusCode.Forbidden);
        var newPin = S((await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{order.OrderId}/anonymous-pin/reset", new { reason = "Пацієнт забув PIN" })))["pin"]);
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin }), HttpStatusCode.Conflict, "PIN_INVALID");
        var issued = await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin = newPin });
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var html = await issued.Content.ReadAsStringAsync();
        Assert.Matches("64[.,]6", html);
        Assert.Contains(code, html);
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/confidential/issue", new { code, pin = newPin }), HttpStatusCode.Conflict, "PIN_ALREADY_USED");

        var log = await Json(await Admin.GetAsync($"{Lab}/result-access-log?orderId={order.OrderId}&confidentialOnly=true&from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}"));
        var actions = log["rows"]!.AsArray().Select(r => S(r!["actionCode"])).ToList();
        Assert.Contains(ResultAccessActions.Issue, actions);
        Assert.Contains(ResultAccessActions.IssueDenied, actions);
        Assert.Contains(ResultAccessActions.IssueLocked, actions);
        Assert.Contains(ResultAccessActions.Unlock, actions);
    }

    [Fact, Trait("TZ", "FR-GAP-004.4")]
    public async Task Settings_payer_flag_and_external_rule_for_confidential_results()
    {
        try
        {
            await Json(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { confidentialPatientNotice = "CONTACT_DOCTOR" }));
            await Problem(await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { confidentialPatientNotice = "BAD" }), HttpStatusCode.BadRequest);
            Assert.Equal("CONTACT_DOCTOR", S((await Json(await Admin.GetAsync($"{Lab}/settings/lab")))["confidentialPatientNotice"]));
            // лише конфіденційні тести — без сповіщення «результат готовий»
            var secret = await NewTestAsync(confidential: true);
            var o = await LabFlow.ReceivedOrder(_f, new[] { secret });
            await ReleaseAsync(o, 9, secret);
            var templates = await _f.InTenantAsync(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == o.OrderId).Select(n => n.TemplateCode).ToListAsync());
            Assert.DoesNotContain("RESULT_READY", templates);
        }
        finally { await Admin.PutAsJsonAsync($"{Lab}/settings/lab", new { confidentialPatientNotice = "NONE" }); }

        // договір клієнта дозволяє показ конфіденційного в порталі клініки
        var payerCode = "CONF" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var payer = await Json(await Admin.PostAsJsonAsync($"{Lab}/payers", new { code = payerCode, name = "Клініка конфіденційна", kind = "CLINIC", coveragePct = 100, allowConfidentialPortal = true, isActive = true }));
        Assert.True(payer["allowConfidentialPortal"]!.GetValue<bool>());

        // зовнішня передача: конфіденційний — лише з дозволом довідника; анонімне замовлення — ніколи
        var def = new LabTestDefinition { Code = "X", IsConfidential = true };
        var t = new LabOrderTest { TestCode = "X", Test = def };
        Assert.False(ConfidentialPolicy.ExternalAllowed(t, new LabOrder()));
        def.ConfidentialExternalAllowed = true;
        Assert.True(ConfidentialPolicy.ExternalAllowed(t, new LabOrder()));
        Assert.False(ConfidentialPolicy.ExternalAllowed(t, new LabOrder { IsAnonymous = true }));
        Assert.True(ConfidentialPolicy.ExternalAllowed(new LabOrderTest { TestCode = "Y", Test = new LabTestDefinition { Code = "Y" } }, new LabOrder()));
    }
}

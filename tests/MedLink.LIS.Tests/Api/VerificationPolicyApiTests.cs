using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

/// <summary>
/// Політика верифікації (AV1) і критичні значення (CV1) за рішеннями наради з ХОКЛ 04.12.2026:
/// режими OFF / PRECHECK / FULL, нічого назовні без людського VERIFIED, верифікація направлення однією дією,
/// критичне значення не блокує верифікацію, сповіщення будь-яким способом, кабінет пацієнта — після запису сповіщення.
/// </summary>
[Collection("api")]
public class VerificationPolicyApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public VerificationPolicyApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
        if (code != null) Assert.Equal(code, node["code"]!.GetValue<string>());
        return node;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string? Sn(JsonNode? n) => n?.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    private async Task<(string OrderId, Dictionary<string, string> Tests)> OrderAsync(params string[] codes)
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var patient = S((await Json(await reg.PostAsJsonAsync($"{Base}/patients", new { lastName = "Політика", firstName = "Пацієнт " + Tag(), birthDate = "1971-04-05", gender = "M" })))["id"]);
        var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, testIds = codes }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await nurse.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await Tech.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await Tech.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(detail["id"]), detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"])));
    }

    private Task<HttpResponseMessage> Enter(string id, double value) => Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = value });
    private async Task<JsonNode> Row(string id) => await Json(await Tech.GetAsync($"{Base}/results/{id}"));

    private async Task<JsonNode> SetVerification(string mode, string reason = "тест політики")
    {
        var s = await Json(await Admin.GetAsync($"{Base}/settings/verification"));
        s["autoverifyMode"] = mode; s["reason"] = reason;
        return await Json(await Admin.PutAsJsonAsync($"{Base}/settings/verification", s));
    }

    private async Task<JsonNode> SetCritical(string mode, Action<JsonNode>? edit = null)
    {
        var s = await Json(await Admin.GetAsync($"{Base}/settings/critical"));
        s["notifyMode"] = mode; s["reason"] = "тест критичних значень";
        edit?.Invoke(s);
        return await Json(await Admin.PutAsJsonAsync($"{Base}/settings/critical", s));
    }

    [Fact]
    public async Task Precheck_is_default_and_manual_normal_stays_resulted_with_attention_and_is_not_released()
    {
        var s = await Json(await Admin.GetAsync($"{Base}/settings/verification"));
        Assert.Equal("PRECHECK", S(s["autoverifyMode"]));
        var (_, t) = await OrderAsync("GLU");
        var glu = await Json(await Enter(t["GLU"], 5.0));
        Assert.Equal("RESULTED", S(glu["status"]));
        Assert.False(glu["isAutoVerified"]!.GetValue<bool>());
        Assert.Equal("ATTENTION", S(glu["precheckStatus"]));
        Assert.Contains("введено вручну", S(glu["autoVerifyBlockReason"]));
        Assert.Null(glu["releasedAt"]);
    }

    [Fact]
    public async Task Off_mode_writes_no_precheck_mark_and_full_mode_never_autoverifies_manual_value()
    {
        try
        {
            await SetVerification("OFF");
            var (_, t) = await OrderAsync("GLU", "CREAT");
            var glu = await Json(await Enter(t["GLU"], 5.0));
            Assert.Equal("RESULTED", S(glu["status"]));
            Assert.Null(glu["precheckStatus"]);

            await SetVerification("FULL");
            var creat = await Json(await Enter(t["CREAT"], 80));
            Assert.NotEqual("AUTO_VERIFIED", S(creat["status"]));
            Assert.Equal("ATTENTION", S(creat["precheckStatus"]));
        }
        finally { await SetVerification("PRECHECK"); }
    }

    [Fact]
    public async Task Mode_change_requires_reason_is_audited_and_autoverify_needs_selection()
    {
        var s = await Json(await Admin.GetAsync($"{Base}/settings/verification"));
        s["autoverifyMode"] = "OFF"; s["reason"] = null;
        await Problem(await Admin.PutAsJsonAsync($"{Base}/settings/verification", s), HttpStatusCode.BadRequest);
        await Problem(await Doctor.PutAsJsonAsync($"{Base}/settings/verification", s), HttpStatusCode.Forbidden);
        var reason = "перевірка аудиту " + Tag();
        try { await SetVerification("OFF", reason); }
        finally { await SetVerification("PRECHECK"); }
        Assert.True(await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().AnyAsync(a => a.Action == "VERIFICATION_MODE_CHANGED" && a.Comment == reason)));

        await Problem(await Tech.PostAsJsonAsync($"{Base}/worklist/autoverify", new { }), HttpStatusCode.BadRequest, "SELECTION_REQUIRED");
        await Problem(await Tech.PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = Array.Empty<string>() }), HttpStatusCode.BadRequest, "SELECTION_REQUIRED");
    }

    [Fact]
    public async Task Verify_order_requires_review_of_confirm_and_single_items_then_verifies_all_in_one_action()
    {
        var (orderId, t) = await OrderAsync("GLU", "CREAT", "K");
        await Json(await Enter(t["GLU"], 5.0));
        await Json(await Enter(t["CREAT"], 140));
        await Json(await Enter(t["K"], 7.5));

        var problem = await Problem(await Doctor.PostAsJsonAsync($"{Base}/orders/{orderId}/verify", new { }), HttpStatusCode.Conflict, "REVIEW_REQUIRED");
        Assert.Equal(3, problem["errors"]!["orderTestIds"]!.AsArray().Count);
        Assert.Equal("RESULTED", S((await Row(t["GLU"]))["status"]));

        // Критичне переглянуто, але без коментаря — нічого не змінено
        var noComment = new { items = new[] { new { orderTestId = t["GLU"], reviewed = true, comment = (string?)null }, new { orderTestId = t["CREAT"], reviewed = true, comment = (string?)null }, new { orderTestId = t["K"], reviewed = true, comment = (string?)null } } };
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/orders/{orderId}/verify", noComment), HttpStatusCode.Conflict, "REVIEW_REQUIRED");

        var ok = new { items = new[] { new { orderTestId = t["GLU"], reviewed = true, comment = (string?)null }, new { orderTestId = t["CREAT"], reviewed = true, comment = (string?)null }, new { orderTestId = t["K"], reviewed = true, comment = (string?)"Повторне визначення підтверджує" } } };
        var res = await Json(await Doctor.PostAsJsonAsync($"{Base}/orders/{orderId}/verify", ok));
        Assert.Equal(3, res["verified"]!.GetValue<int>());
        foreach (var code in new[] { "GLU", "CREAT", "K" }) Assert.Equal("VERIFIED", S((await Row(t[code]))["status"]));
        Assert.Equal("ORDER", S((await Row(t["GLU"]))["verificationMode"]));
    }

    [Fact]
    public async Task Hokl_transition_profile_sets_precheck_and_critical_after_within_30_minutes()
    {
        var before = await Json(await Admin.GetAsync($"{Base}/settings/lab"));
        await Json(await Admin.PostAsync($"{Base}/settings/lab/profiles/HOKL_TRANSITION/apply", null));
        var v = await Json(await Admin.GetAsync($"{Base}/settings/verification"));
        var c = await Json(await Admin.GetAsync($"{Base}/settings/critical"));
        Assert.Equal("PRECHECK", S(v["autoverifyMode"]));
        Assert.Equal("AFTER_WITHIN_N", S(c["notifyMode"]));
        Assert.Equal(30, c["notifyMinutes"]!.GetValue<int>());
        Assert.True(c["notifyEnabled"]!.GetValue<bool>());
        Assert.Contains("IN_PERSON", c["methods"]!.AsArray().Select(m => S(m)));
        var lab = await Json(await Admin.GetAsync($"{Base}/settings/lab"));
        Assert.Equal("WARN", S(lab["qcEnforcementMode"]));
        Assert.False(lab["qcRerouteOnFail"]!.GetValue<bool>());
        Assert.True(lab["receiveAllowsUncollected"]!.GetValue<bool>());
        Assert.Equal(30, lab["criticalEscalationMinutes"]!.GetValue<int>());
        await Json(await Admin.PutAsJsonAsync($"{Base}/settings/lab", new
        {
            qcEnforcementMode = S(before["qcEnforcementMode"]), qcRerouteOnFail = before["qcRerouteOnFail"]!.GetValue<bool>(),
            receiveAllowsUncollected = before["receiveAllowsUncollected"]!.GetValue<bool>()
        }));
        // повертаємо попередній профіль і перемикачі, щоб не впливати на інші тести колекції
        var profile = Sn(before["clinicProfile"]);
        if (profile != null) await Json(await Admin.PostAsync($"{Base}/settings/lab/profiles/{profile}/apply", null));
        c["notifyEnabled"] = before["criticalNotifyEnabled"]?.GetValue<bool>() ?? false;
        c["methods"] = new JsonArray("PHONE", "IN_PERSON", "MIS", "LIS", "OTHER");
        await Json(await Admin.PutAsJsonAsync($"{Base}/settings/critical", c));
    }

    // ------------------------------------------------------------------ критичні значення
    [Fact]
    public async Task Bench_rows_mark_critical_value_without_notice_until_the_notice_is_recorded()
    {
        var (orderId, t) = await OrderAsync("K");
        var k = await Json(await Enter(t["K"], 7.5));
        var resultId = S(k["resultId"]);
        async Task<JsonNode> BenchRow()
        {
            var detail = await Json(await Tech.GetAsync($"{Base}/worklist/orders/{orderId}"));
            var row = detail["tests"]?.AsArray().FirstOrDefault(r => S(r!["orderTestId"]) == t["K"]);
            Assert.True(row?["criticalNoticePending"] != null, detail.ToJsonString()[..Math.Min(3000, detail.ToJsonString().Length)]);
            return row!;
        }
        Assert.True((await BenchRow())["criticalNoticePending"]!.GetValue<bool>());
        await Json(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "PHONE", recipientName = "Ткаченко В. П.", recipientRole = "ORDERING_DOCTOR", readback = true }));
        Assert.False((await BenchRow())["criticalNoticePending"]!.GetValue<bool>());
    }

    [Fact]
    public async Task After_mode_verifies_critical_without_notice_portal_waits_for_notice_in_person_without_phone()
    {
        var (_, t) = await OrderAsync("K");
        var k = await Json(await Enter(t["K"], 7.5));
        var resultId = S(k["resultId"]);
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { }), HttpStatusCode.BadRequest);
        var verified = await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія" }));
        Assert.Equal("VERIFIED", S(verified["status"]));
        Assert.Null(verified["releasedAt"]);

        var notice = await Json(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "IN_PERSON", recipientName = "Ткаченко В. П.", recipientRole = "ORDERING_DOCTOR" }));
        Assert.False(notice["notices"]![0]!["isLate"]!.GetValue<bool>());
        var after = await Row(t["K"]);
        var progressive = await _f.InTenantAsync(db => db.Settings.AsNoTracking().Select(s => new { s.ProgressiveRelease, s.ResultPublishOn }).FirstAsync());
        if (progressive.ProgressiveRelease && progressive.ResultPublishOn == "RELEASED") Assert.NotNull(after["releasedAt"]);

        var journal = await Json(await Tech.GetAsync($"{Base}/critical-notifications/journal?testCode=K"));
        var row = journal["rows"]!.AsArray().First(r => S(r!["resultId"]) == resultId)!;
        Assert.Equal("IN_PERSON", S(row["method"]));
        Assert.Equal("Ткаченко В. П.", S(row["recipientName"]));
        Assert.True(journal["summary"]!["total"]!.GetValue<int>() >= 1);
        var xlsx = await Tech.GetAsync($"{Base}/critical-notifications/journal?testCode=K&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Before_verify_mode_requires_notice_and_notice_validation_rules()
    {
        var (_, t) = await OrderAsync("K");
        var k = await Json(await Enter(t["K"], 7.6));
        var resultId = S(k["resultId"]);
        try
        {
            await SetCritical("BEFORE_VERIFY");
            await Problem(await Doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія" }), HttpStatusCode.Conflict, "CRITICAL_NOTICE_REQUIRED");
            // Телефон без read-back, заборонений спосіб, час у майбутньому — відхиляються
            await Problem(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "PHONE", recipientName = "Лікар", readback = false }), HttpStatusCode.BadRequest);
            await Problem(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "SMS", recipientName = "Лікар" }), (HttpStatusCode)422, "METHOD_NOT_ALLOWED");
            await Problem(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "MIS", recipientName = "Лікар", notifiedAt = DateTime.UtcNow.AddHours(2) }), HttpStatusCode.BadRequest);
            // Телефон необов'язковий: дзвінок із read-back без номера
            await Json(await Tech.PostAsJsonAsync($"{Base}/critical-notifications", new { resultIds = new[] { resultId }, method = "PHONE", recipientName = "Лікар " + Tag(), readback = true }));
            var verified = await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія, лікаря повідомлено" }));
            Assert.Equal("VERIFIED", S(verified["status"]));
        }
        finally { await SetCritical("AFTER_WITHIN_N"); }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

/// <summary>Хвиля 0, потік I: аудит результатів (B1–B5) і безпечна групова верифікація (A2).</summary>
[Collection("api")]
public class ResultAuditApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ResultAuditApiTests(LisApiFactory f) => _f = f;

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static Task<JsonNode> Json(HttpResponseMessage r) => ConnectorTestLab.Json(r);

    private Task Db(Func<LisDbContext, Task> fn, string tenantId) => _f.Db(async db => { await fn(db); return 0; }, tenantId);
    private Task<T> Db<T>(Func<LisDbContext, Task<T>> fn, string tenantId) => _f.Db(fn, tenantId);

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
        if (code != null) Assert.Equal(code, node["code"]?.GetValue<string>());
        return node;
    }

    private sealed record Rig(ConnectorTestLab Lab, string Code, string AnalyzerId, ConnectorTestOrder Order, string TestId);

    private async Task<Rig> RigAsync(params string[] extraTests)
    {
        var lab = await ConnectorTestLab.CreateAsync(_f);
        var code = await lab.NewTestAsync("AU");
        var analyzerId = await lab.NewAnalyzerAsync("MINDRAY240", ("AUX", code, 1.0));
        var order = await lab.ReceivedOrderAsync(new[] { code }.Concat(extraTests).ToArray());
        return new Rig(lab, code, analyzerId, order, order.Test(code));
    }

    private static Task<HttpResponseMessage> PostResult(Rig r, string key, string value, DateTime? measuredAt = null) =>
        r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/results", new
        {
            analyzerId = r.AnalyzerId, receivedAt = DateTime.UtcNow, rawMessageId = key,
            results = new[] { new { barcode = r.Order.Barcode, analyzerCode = "AUX", value, flags = "N", measuredAt } }
        });

    private static string Key(string tag) => Guid.NewGuid().ToString("N");

    // ------------------------------------------------------------------ B1 + B3 + B4

    [Fact]
    public async Task Correcting_an_instrument_value_requires_a_reason_and_creates_a_new_version_while_the_instrument_value_stays()
    {
        var r = await RigAsync();
        var key = Key("a1");
        var measured = DateTime.UtcNow.AddMinutes(-7);
        Assert.Equal(1, (await Json(await PostResult(r, key, "5.0", measured)))["matched"]!.GetValue<int>());

        // B3: без причини — 422; «Інше» без тексту — 422; невідомий код — 422
        await Problem(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 7.5 }), HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED");
        await Problem(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 7.5, reasonCode = "OTHER" }), HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED");
        await Problem(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 7.5, reasonCode = "NOPE" }), HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED");
        await Db(async db => Assert.Equal(5.0, (await db.Results.SingleAsync(x => x.OrderTestId == r.TestId)).NumericValue), r.Lab.TenantId);

        var row = await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 7.5, reasonCode = "TYPO", reasonText = "Перевірено повторно" }));
        Assert.Equal("CORRECTED", S(row["resultSource"]));

        await Db(async db =>
        {
            var res = await db.Results.SingleAsync(x => x.OrderTestId == r.TestId);
            Assert.Equal(7.5, res.NumericValue);
            Assert.True(res.IsCorrected);
            Assert.Equal("5", res.InstrumentValue);
            Assert.Equal(key, res.RawMessageId);                  // зв'язок із повідомленням приладу збережено
            Assert.NotNull(res.MeasuredAt);                       // час вимірювання збережено
            Assert.Equal("N", res.AnalyzerFlags);                 // прапорці приладу збережено
            Assert.Equal(r.AnalyzerId, res.AnalyzerId);
            Assert.NotNull(res.EnteredById);                      // автор — працівник
            var attempts = await db.ResultAttempts.Where(a => a.OrderTestId == r.TestId).OrderBy(a => a.AttemptNo).ToListAsync();
            Assert.Equal(2, attempts.Count);
            Assert.Equal(5.0, attempts[0].NumericValue);          // значення приладу незмінне
            Assert.StartsWith("SYSTEM:", attempts[0].EnteredById);
            Assert.False(attempts[0].IsAccepted);
            Assert.Equal("CORRECTION", attempts[1].Kind);
            Assert.Equal(7.5, attempts[1].NumericValue);
            Assert.Equal(key, attempts[1].RawMessageId);
            Assert.Equal("TYPO", attempts[1].ReasonCode);
            Assert.NotNull(attempts[1].EnteredById);
            Assert.DoesNotContain("SYSTEM", attempts[1].EnteredById!);
        }, r.Lab.TenantId);

        // B4: історія — хто, дія, причина, джерело; без SUPERSEDED і без дубля v1
        var history = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/{r.TestId}/history"))).AsArray();
        Assert.DoesNotContain(history, h => S(h!["action"]) == "SUPERSEDED");
        Assert.Equal(history.Count, history.Select(h => S(h!["action"]) + "/" + h!["version"]).Distinct().Count());
        var corrected = history.Single(h => S(h!["action"]) == "CORRECTED")!;
        Assert.Equal("EMPLOYEE", S(corrected["actorKind"]));
        Assert.Equal("TYPO", S(corrected["reasonCode"]));
        Assert.Equal("Помилка введення", S(corrected["reasonName"]));
        Assert.Equal("Перевірено повторно", S(corrected["reasonText"]));
        Assert.Equal("CORRECTION", S(corrected["source"]));
        Assert.Equal("5", S(corrected["instrumentValue"]));
        var entered = history.Single(h => S(h!["action"]) == "ENTERED")!;
        Assert.Equal("INSTRUMENT", S(entered["actorKind"]));
        Assert.StartsWith("Прилад", S(entered["actorName"]));
        Assert.Equal("INSTRUMENT", S(entered["source"]));
        Assert.Equal(key, S(entered["rawMessageId"]));

        var reasons = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/correction-reasons"))).AsArray();
        Assert.Contains(reasons, x => S(x!["code"]) == "TYPO");
        Assert.Contains(reasons, x => S(x!["code"]) == "OTHER" && x!["requiresText"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Correcting_a_report_keeps_the_full_conclusion_text_in_the_history_and_an_unchanged_save_needs_no_reason()
    {
        var r = await RigAsync();
        var first = new string('а', 300);
        await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 4.2, reportText = first }));
        // значення не змінюється — причина не потрібна
        await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 4.2, reportText = first, comment = "уточнено коментар" }));
        var second = first + " доповнено";
        await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 4.2, reportText = second, reasonCode = "OTHER", reasonText = "Доповнено висновок" }));
        var history = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/{r.TestId}/history"))).AsArray();
        Assert.Contains(history, h => S(h!["action"]) == "ENTERED" && S(h["reportText"]) == first);
        Assert.Contains(history, h => S(h!["action"]) == "CORRECTED" && h["reasonCode"]?.GetValue<string>() == "OTHER" && S(h["reportText"]) == second);
    }

    // ------------------------------------------------------------------ B2

    [Fact]
    public async Task A_retransmission_never_overwrites_a_technician_correction()
    {
        var r = await RigAsync();
        var key = Key("b2");
        await Json(await PostResult(r, key, "5.0"));
        await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 7.5, reasonCode = "INSTRUMENT_ERROR" }));

        // той самий ключ (відтворення журналу): дублікат за всією історією, а не за поточним полем
        var again = await Json(await PostResult(r, key, "5.0"));
        Assert.Equal(0, again["matched"]!.GetValue<int>());
        Assert.Equal(1, again["duplicates"]!.GetValue<int>());

        // інший ключ для виправленого значення: не перезаписує, потрапляє в незіставлені з причиною
        var other = await Json(await PostResult(r, Key("b2x"), "9.9"));
        Assert.Equal(0, other["matched"]!.GetValue<int>());
        Assert.Contains("виправлено вручну", S(other["unmatched"]![0]!["reason"]));

        await Db(async db =>
        {
            var res = await db.Results.SingleAsync(x => x.OrderTestId == r.TestId);
            Assert.Equal(7.5, res.NumericValue);
            Assert.Equal(2, await db.ResultAttempts.CountAsync(a => a.OrderTestId == r.TestId));
        }, r.Lab.TenantId);
    }

    [Fact]
    public async Task The_same_message_key_is_stored_once_and_messages_without_a_key_keep_working()
    {
        var r = await RigAsync();
        var key = Key("b2m");
        object Msg(string? k) => new { analyzerId = r.AnalyzerId, direction = "IN", protocol = "ASTM", rawText = "R|1|AUX|5.0", receivedAt = DateTime.UtcNow, parsedOk = true, resultsCount = 1, messageKey = k };
        var m1 = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(key)));
        var m2 = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(key)));
        Assert.Equal(S(m1["id"]), S(m2["id"]));
        var n1 = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(null)));
        var n2 = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(null)));
        Assert.NotEqual(S(n1["id"]), S(n2["id"]));
        await Db(async db => Assert.Equal(1, await db.AnalyzerMessages.CountAsync(m => m.AnalyzerId == r.AnalyzerId && m.MessageKey == key)), r.Lab.TenantId);
    }

    [Fact]
    public void Message_key_is_a_stable_sha256_of_analyzer_and_text()
    {
        var a = MedLink.LIS.Core.Contracts.MessageKeys.Compute("an1", "R|1|GLU|5.4");
        Assert.Equal(32, a.Length);
        Assert.True(Guid.TryParseExact(a, "N", out _));
        Assert.Equal(a, MedLink.LIS.Core.Contracts.MessageKeys.Compute("an1", "R|1|GLU|5.4"));
        Assert.NotEqual(a, MedLink.LIS.Core.Contracts.MessageKeys.Compute("an2", "R|1|GLU|5.4"));
        Assert.NotEqual(a, MedLink.LIS.Core.Contracts.MessageKeys.Compute("an1", "R|1|GLU|5.5"));
        var cfg = new MedLink.LIS.Core.Contracts.AnalyzerConfigDto { AnalyzerId = "an1" };
        var parsed = MedLink.LIS.Core.Protocols.AnalyzerInboundMessage.Other("x", null);
        Assert.Equal(a, MedLink.LabConnector.Pipeline.ResultPipeline.BuildBatch(cfg, parsed, DateTime.UtcNow, a).RawMessageId);
    }

    // ------------------------------------------------------------------ B3 delete + B5

    [Fact]
    public async Task Deleting_a_result_requires_a_reason_and_keeps_it_in_the_history()
    {
        var r = await RigAsync();
        await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 4.2 }));
        await Problem(await r.Lab.Admin.DeleteAsync($"{Base}/results/{r.TestId}"), HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED");
        var withBody = new HttpRequestMessage(HttpMethod.Delete, $"{Base}/results/{r.TestId}") { Content = JsonContent.Create(new { reasonCode = "DUPLICATE" }) };
        await Json(await r.Lab.Admin.SendAsync(withBody));
        var history = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/{r.TestId}/history"))).AsArray();
        var deleted = history.Single(h => S(h!["action"]) == "DELETED")!;
        Assert.Equal("DUPLICATE", S(deleted["reasonCode"]));
        Assert.Equal("EMPLOYEE", S(deleted["actorKind"]));
    }

    [Fact]
    public async Task A_raw_instrument_message_linked_to_a_result_cannot_be_deleted_but_an_unlinked_one_can()
    {
        var r = await RigAsync();
        var key = Key("b5");
        var linked = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", new { analyzerId = r.AnalyzerId, direction = "IN", protocol = "ASTM", rawText = "R|1|AUX|5.0", receivedAt = DateTime.UtcNow, parsedOk = true, resultsCount = 1, messageKey = key }));
        var free = await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", new { analyzerId = r.AnalyzerId, direction = "IN", protocol = "ASTM", rawText = "Q|1", receivedAt = DateTime.UtcNow, parsedOk = true, resultsCount = 0, messageKey = Key("b5f") }));
        await Json(await PostResult(r, key, "5.0"));
        await Problem(await r.Lab.Admin.DeleteAsync($"{Base}/analyzers/{r.AnalyzerId}/messages/{S(linked["id"])}"), HttpStatusCode.Conflict, "MESSAGE_LINKED");
        Assert.Equal(HttpStatusCode.NoContent, (await r.Lab.Admin.DeleteAsync($"{Base}/analyzers/{r.AnalyzerId}/messages/{S(free["id"])}")).StatusCode);
        var linkedId = S(linked["id"]);
        await Db(async db => Assert.True(await db.AnalyzerMessages.AnyAsync(m => m.Id == linkedId)), r.Lab.TenantId);
    }

    [Fact]
    public async Task A_new_instrument_message_for_an_unverified_result_appends_an_attempt_and_keeps_the_first_one()
    {
        var r = await RigAsync();
        var k1 = Key("l2a");
        var k2 = Key("l2b");
        await Json(await PostResult(r, k1, "5.0"));
        Assert.Equal(1, (await Json(await PostResult(r, k2, "6.0")))["matched"]!.GetValue<int>());
        await Db(async db =>
        {
            var attempts = await db.ResultAttempts.Where(a => a.OrderTestId == r.TestId).OrderBy(a => a.AttemptNo).ToListAsync();
            Assert.Equal(2, attempts.Count);
            Assert.Equal((5.0, k1, false), (attempts[0].NumericValue!.Value, attempts[0].RawMessageId!, attempts[0].IsAccepted));
            Assert.Equal(("RETRANSMIT", 6.0, k2, true), (attempts[1].Kind, attempts[1].NumericValue!.Value, attempts[1].RawMessageId!, attempts[1].IsAccepted));
            var res = await db.Results.SingleAsync(x => x.OrderTestId == r.TestId);
            Assert.Equal((6.0, k2, false), (res.NumericValue!.Value, res.RawMessageId!, res.IsCorrected));
        }, r.Lab.TenantId);
        var history = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/{r.TestId}/history"))).AsArray();
        Assert.Equal(2, history.Count);
        Assert.All(history, h => Assert.Equal("INSTRUMENT", S(h!["actorKind"])));
        Assert.Contains(history, h => S(h!["action"]) == "CORRECTED" && S(h["rawMessageId"]) == k2);
    }

    [Fact]
    public async Task A_first_manual_entry_needs_no_reason_and_a_save_without_a_value_change_is_not_a_correction()
    {
        var r = await RigAsync();
        var first = await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 3.3 }));
        Assert.Equal("MANUAL", S(first["resultSource"]));
        var same = await Json(await r.Lab.Admin.PutAsJsonAsync($"{Base}/results/{r.TestId}", new { numericValue = 3.3, comment = "перевірено" }));
        Assert.Equal("MANUAL", S(same["resultSource"]));
        await Db(async db =>
        {
            var res = await db.Results.SingleAsync(x => x.OrderTestId == r.TestId);
            Assert.False(res.IsCorrected);
            Assert.Equal(1, await db.ResultAttempts.CountAsync(a => a.OrderTestId == r.TestId));
        }, r.Lab.TenantId);
        var history = (await Json(await r.Lab.Admin.GetAsync($"{Base}/results/{r.TestId}/history"))).AsArray();
        Assert.All(history, h => Assert.Equal("EMPLOYEE", S(h!["actorKind"])));
        Assert.All(history, h => Assert.NotEqual("—", S(h!["actorName"])));
        Assert.DoesNotContain(history, h => h!["reasonCode"] != null);
    }

    [Fact]
    public async Task Retention_keeps_raw_messages_linked_to_results_and_purges_old_unlinked_ones()
    {
        var r = await RigAsync();
        var key = Key("ret");
        var old = DateTime.UtcNow.AddDays(-200);
        object Msg(string k, string text) => new { analyzerId = r.AnalyzerId, direction = "IN", protocol = "ASTM", rawText = text, receivedAt = old, parsedOk = true, resultsCount = 1, messageKey = k };
        var linked = S((await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(key, "R|1|AUX|5.0"))))["id"]);
        var free = S((await Json(await r.Lab.Connector.PostAsJsonAsync($"{Base}/connector/messages", Msg(Key("retf"), "Q|1"))))["id"]);
        await Json(await PostResult(r, key, "5.0"));
        await _f.Services.GetRequiredService<RetentionCleanupService>().RunForTenantAsync(r.Lab.TenantId);
        await Db(async db =>
        {
            Assert.True(await db.AnalyzerMessages.AnyAsync(m => m.Id == linked));
            Assert.False(await db.AnalyzerMessages.AnyAsync(m => m.Id == free));
        }, r.Lab.TenantId);
    }

    [Fact]
    public async Task Demo_history_has_no_auto_verified_deviations()
    {
        var deviations = new[] { "LOW", "HIGH", "ABNORMAL", "CRIT_LOW", "CRIT_HIGH" };
        var count = await _f.InTenantAsync(db => db.Results.AsNoTracking().CountAsync(x => x.IsAutoVerified && deviations.Contains(x.Flag)));
        Assert.Equal(0, count);
        Assert.True(await _f.InTenantAsync(db => db.Results.AsNoTracking().AnyAsync(x => x.IsAutoVerified)), "демо-історія має автоверифіковані результати в нормі");
    }

    // ------------------------------------------------------------------ A2

    private async Task<(Rig R, string[] Ids)> BatchRigAsync(int n)
    {
        var lab = await ConnectorTestLab.CreateAsync(_f);
        var codes = new List<string>();
        for (var i = 0; i < n; i++) codes.Add(await lab.NewTestAsync("GB"));
        var order = await lab.ReceivedOrderAsync(codes.ToArray());
        foreach (var c in codes) await Json(await lab.Admin.PutAsJsonAsync($"{Base}/results/{order.Test(c)}", new { numericValue = 1.0 }));
        var rig = new Rig(lab, codes[0], "", order, order.Test(codes[0]));
        return (rig, codes.Select(c => order.Test(c)).ToArray());
    }

    private Task SetAsync(Rig r, string testId, Action<LabTestResult> change) => Db(async db =>
    {
        var res = await db.Results.SingleAsync(x => x.OrderTestId == testId);
        change(res);
        // чистий стан до верифікації: «Виконано», без автоверифікації
        res.IsAutoVerified = false; res.VerifiedAt = null; res.VerifiedById = null;
        (await db.OrderTests.SingleAsync(x => x.Id == testId)).Status = OrderTestStatuses.Resulted;
        await db.SaveChangesAsync();
    }, r.Lab.TenantId);

    [Fact]
    public async Task Group_verification_takes_clean_results_but_deviations_need_an_explicit_confirmation()
    {
        var (r, ids) = await BatchRigAsync(3);
        await SetAsync(r, ids[0], x => x.Flag = "NORMAL");
        await SetAsync(r, ids[1], x => x.Flag = "HIGH");
        await SetAsync(r, ids[2], x => x.Flag = "NORMAL");

        // відхилення без підтвердження: 409, нічого не верифіковано
        var refused = await Problem(await r.Lab.Admin.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = ids }), HttpStatusCode.Conflict, "ABNORMAL_CONFIRM_REQUIRED");
        Assert.Equal(ids[1], S(refused["errors"]!["abnormalIds"]![0]));
        await Db(async db => Assert.Equal(0, await db.OrderTests.CountAsync(t => ids.Contains(t.Id) && t.Status == OrderTestStatuses.Verified)), r.Lab.TenantId);

        // підтвердження стосується лише переліченого id: інші відхилення не проходять
        var ok = await Json(await r.Lab.Admin.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = ids, confirmedAbnormalIds = new[] { ids[1] } }));
        Assert.Equal(3, ok["verified"]!.GetValue<int>());
        Assert.Empty(ok["skipped"]!.AsArray());
    }

    [Fact]
    public async Task Critical_corrected_report_and_delta_alert_results_are_only_verified_one_by_one()
    {
        var (r, ids) = await BatchRigAsync(5);
        await SetAsync(r, ids[0], x => x.Flag = "CRIT_HIGH");
        await SetAsync(r, ids[1], x => { x.Flag = "NORMAL"; x.IsCorrected = true; });
        await SetAsync(r, ids[2], x => { x.Flag = "NORMAL"; x.ReportText = "Цитологічний висновок"; });
        await SetAsync(r, ids[3], x => { x.Flag = "NORMAL"; x.DeltaAlert = true; });
        await SetAsync(r, ids[4], x => x.Flag = "NORMAL");

        var res = await Json(await r.Lab.Admin.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = ids, confirmedAbnormalIds = ids }));
        var skipped = res["skipped"]!.AsArray();
        foreach (var i in new[] { 0, 1, 2, 3 })
            Assert.Contains(skipped, s => S(s!["id"]) == ids[i] && S(s["code"]) == "SINGLE_ONLY");
        Assert.DoesNotContain(skipped, s => S(s!["id"]) == ids[4]);
        Assert.Equal(new[] { ids[4] }, res["verifiedIds"]!.AsArray().Select(x => S(x)).ToArray());
    }

    [Fact]
    public async Task Results_of_a_defective_sample_are_only_verified_one_by_one()
    {
        var (r, ids) = await BatchRigAsync(2);
        foreach (var id in ids) await SetAsync(r, id, x => x.Flag = "NORMAL");
        await Db(async db =>
        {
            foreach (var test in await db.OrderTests.Include(t => t.Sample).Where(t => ids.Contains(t.Id)).ToListAsync())
                test.Sample!.IsHemolyzed = true;
            await db.SaveChangesAsync();
        }, r.Lab.TenantId);
        var res = await Json(await r.Lab.Admin.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = ids }));
        Assert.Equal(0, res["verified"]!.GetValue<int>());
        Assert.All(res["skipped"]!.AsArray(), s => Assert.Equal("SINGLE_ONLY", S(s!["code"])));
    }

    [Fact]
    public async Task Group_verification_is_blocked_by_an_active_qc_lockout()
    {
        var (r, ids) = await BatchRigAsync(2);
        await SetAsync(r, ids[0], x => x.Flag = "NORMAL");
        await SetAsync(r, ids[1], x => x.Flag = "NORMAL");
        var code = await Db(async db => (await db.OrderTests.AsNoTracking().SingleAsync(t => t.Id == ids[0])).TestCode, r.Lab.TenantId);
        var analyzerId = await r.Lab.NewAnalyzerAsync("MINDRAY240", ("QCX", code, 1.0));
        await SetAsync(r, ids[0], x => x.AnalyzerId = analyzerId);
        await Db(async db =>
        {
            db.Lockouts.Add(new LabAnalyzerLockout { AnalyzerId = analyzerId, TestCode = code, Reason = "Westgard 1-3s" });
            await db.SaveChangesAsync();
        }, r.Lab.TenantId);
        var res = await Json(await r.Lab.Admin.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = ids }));
        Assert.Contains(res["skipped"]!.AsArray(), s => S(s!["id"]) == ids[0] && S(s["code"]) == "SINGLE_ONLY");
        Assert.Equal(new[] { ids[1] }, res["verifiedIds"]!.AsArray().Select(x => S(x)).ToArray());
    }
}

/// <summary>A5: демо-організація ХОКЛ без автоверифікованих відхилень.</summary>
[Collection("hokl")]
public class ResultAuditHoklTests
{
    private readonly HoklApiFactory _f;
    public ResultAuditHoklTests(HoklApiFactory f) => _f = f;

    [Fact]
    public async Task Hokl_demo_has_no_auto_verified_deviations()
    {
        await _f.HoklAsync("admin");
        var deviations = new[] { "LOW", "HIGH", "ABNORMAL", "CRIT_LOW", "CRIT_HIGH" };
        var count = await _f.InHoklAsync((_, db) => db.Results.AsNoTracking().CountAsync(x => x.IsAutoVerified && deviations.Contains(x.Flag)));
        Assert.Equal(0, count);
        var tests = await _f.InHoklAsync((_, db) => db.OrderTests.AsNoTracking().CountAsync(t => t.Status == OrderTestStatuses.AutoVerified && t.Result != null && deviations.Contains(t.Result.Flag)));
        Assert.Equal(0, tests);
    }
}

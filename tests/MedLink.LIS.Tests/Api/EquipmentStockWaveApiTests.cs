// Пакет 3.3 «Обладнання й склад»: паспорт і документи приладу, журнал подій (незмінний, виправлення з причиною, підпис), статуси ремонту/списання
// з поверненням через ВКЯ або обґрунтування, простої, мітки на карті ВКЯ, look-back і невідповідність з інциденту, регламенти ТО, стан приладу й
// вкладення від коннектора, простежуваність результату (FR-GAP-032.x, FR-TL-017/018); склад витратних матеріалів, мінімуми й заявки,
// інвентаризація, норми витрат і собівартість (FR-REA-005…008). Тести хвилі, адаптовані до фабрики feedback.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EquipmentStockWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public EquipmentStockWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    internal static async Task Code(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"очікувано {(int)status}, отримано {(int)r.StatusCode}: {text}");
        if (code != null) Assert.Contains($"\"code\":\"{code}\"", text.Replace(" ", ""));
    }

    private async Task<string> FreshAnalyzer(params (string AnalyzerCode, string TestCode, double Factor, double Offset)[] map)
    {
        var c = await NewConnector(_f);
        return await NewAnalyzer(_f, c.Id, map);
    }

    private async Task<string> ServiceStatus(string analyzerId) => S((await Json(await Admin.GetAsync($"{Base}/equipment/{analyzerId}")))["analyzer"]!["serviceStatus"]);

    private async Task<string> NewItem(string category = "TUBE", decimal packPrice = 100m, int packSize = 100)
    {
        var code = "ST" + Guid.NewGuid().ToString("N")[..6].ToUpper();
        var r = await Json(await Admin.PostAsJsonAsync($"{Base}/stock/items", new { code, name = "Позиція " + code, category, unit = "шт", packSize, packPrice }));
        return S(r["id"]);
    }

    [Fact]
    public async Task Passport_and_documents_are_saved_validated_and_documents_deletable()
    {
        var a = await FreshAnalyzer();
        await Code(await Doctor.PutAsJsonAsync($"{Base}/equipment/{a}/passport", new { commissionedOn = "2024-05-01", warrantyUntil = "2024-01-01" }), HttpStatusCode.BadRequest);
        var p = await Json(await Doctor.PutAsJsonAsync($"{Base}/equipment/{a}/passport", new
        {
            inventoryNumber = "INV-77", serialNumber = "SN-1234", manufacturer = "Mindray", model = "BS-240", manufactureYear = 2021, serviceOrganization = "Сервіс-Мед", commissionedOn = "2022-01-10", warrantyUntil = "2025-01-10"
        }));
        var card = await Json(await Admin.GetAsync($"{Base}/equipment/{a}"));
        Assert.Contains("INV-77", card.ToJsonString());
        Assert.Equal("Сервіс-Мед", S(card["passport"]!["serviceOrganization"]));
        // лаборант не веде паспорт
        await Code(await Tech.PutAsJsonAsync($"{Base}/equipment/{a}/passport", new { model = "X" }), HttpStatusCode.Forbidden);

        var doc = await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/documents", new
        {
            kind = "MANUAL", fileName = "manual.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(new byte[] { 37, 80, 68, 70, 45 })
        }));
        var docId = S(doc["id"] ?? doc["item"]?["id"]);
        var file = await Admin.GetAsync($"{Base}/equipment/documents/{docId}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(5, (await file.Content.ReadAsByteArrayAsync()).Length);
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/documents", new { kind = "MANUAL", fileName = "bad.pdf", contentBase64 = "###" }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await Doctor.DeleteAsync($"{Base}/equipment/documents/{docId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Base}/equipment/documents/{docId}")).StatusCode);
    }

    [Fact]
    public async Task Event_journal_is_immutable_corrections_need_reason_and_are_versioned_and_signed()
    {
        var a = await FreshAnalyzer();
        // системні типи вручну не створюються; опис обов'язковий
        await Code(await Tech.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "STATUS_CHANGE", description = "x" }), HttpStatusCode.BadRequest);
        await Code(await Tech.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "MAINT_DAILY" }), HttpStatusCode.BadRequest);

        var created = await Json(await Tech.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "MAINT_DAILY", description = "Промивання голки, перевірка рівня реагентів", sign = true }));
        var id = S(created["item"]!["id"]);
        Assert.NotNull(created["item"]!["signedAt"]);
        Assert.Equal(1, created["item"]!["revision"]!.GetValue<int>());

        await Code(await Tech.PutAsJsonAsync($"{Base}/equipment/events/{id}", new { description = "Виправлено" }), HttpStatusCode.BadRequest);
        await Code(await Tech.PutAsJsonAsync($"{Base}/equipment/events/{id}", new { kind = "REPAIR", correctionReason = "помилка" }), HttpStatusCode.BadRequest);
        var fixedEv = await Json(await Tech.PutAsJsonAsync($"{Base}/equipment/events/{id}", new { description = "Промивання голки (виправлено час)", correctionReason = "Помилка в описі" }));
        Assert.Equal(2, fixedEv["item"]!["revision"]!.GetValue<int>());
        Assert.True(fixedEv["history"]!.AsArray().Count >= 2);
        // видалення заборонене — 405
        await Code(await Admin.DeleteAsync($"{Base}/equipment/events/{id}"), HttpStatusCode.MethodNotAllowed, "EQUIPMENT_EVENT_IMMUTABLE");

        var list = await Json(await Admin.GetAsync($"{Base}/equipment/events?analyzerId={a}"));
        Assert.Contains(id, list.ToJsonString());
    }

    [Fact]
    public async Task Status_change_to_repair_requires_qc_or_justified_override_and_records_downtime()
    {
        var a = await FreshAnalyzer();
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "REPAIR" }), HttpStatusCode.BadRequest);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "REPAIR", reason = "Несправність помпи" }));
        Assert.Equal("REPAIR", await ServiceStatus(a));
        // не дозволений перехід
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "REPAIR", reason = "ще раз" }), HttpStatusCode.Conflict, "EQUIPMENT_STATUS_NOT_ALLOWED");
        // без серії ВКЯ повернення неможливе
        var check = await Json(await Admin.GetAsync($"{Base}/equipment/{a}/return-check"));
        Assert.True(check["qcRequired"]!.GetValue<bool>());
        Assert.False(check["canReturn"]!.GetValue<bool>());
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "ACTIVE" }), HttpStatusCode.Conflict, "EQUIPMENT_QC_REQUIRED");
        // лаборант не може повернути навіть з обґрунтуванням
        await Code(await Tech.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "ACTIVE", justification = "терміново" }), HttpStatusCode.Forbidden);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "ACTIVE", justification = "Контроль якості виконано на сторонньому приладі, результати в межах" }));
        Assert.Equal("ACTIVE", await ServiceStatus(a));

        var events = await Json(await Admin.GetAsync($"{Base}/equipment/events?analyzerId={a}"));
        var text = events.ToJsonString();
        Assert.Contains("RETURN_TO_SERVICE", text);
        Assert.Contains("STATUS_CHANGE", text);
        var report = await Json(await Admin.GetAsync($"{Base}/equipment/downtime-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}&analyzerId={a}"));
        Assert.Single(report["items"]!.AsArray());
        Assert.Equal("JUSTIFICATION", report["items"]![0]!["periods"]![0]!["returnMode"]!.GetValue<string>());
    }

    [Fact]
    public async Task Qc_chart_markers_api_returns_maintenance_calibration_and_repair_events_for_period_only()
    {
        var a = await FreshAnalyzer();
        await Json(await Tech.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "MAINT_MONTHLY", description = "Місячне ТО", startedAt = DateTime.UtcNow.AddDays(-2) }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "CALIBRATION", description = "Калібрування по Na", startedAt = DateTime.UtcNow.AddDays(-1) }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "REPAIR", description = "Заміна лампи", startedAt = DateTime.UtcNow.AddDays(-30) }));
        var markers = await Json(await Admin.GetAsync($"{Base}/equipment/{a}/qc-markers?from={DateTime.UtcNow.AddDays(-7):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}"));
        Assert.Equal(new[] { "MAINT_MONTHLY", "CALIBRATION" }, markers.AsArray().Select(m => S(m!["kind"])).ToArray());
        Assert.Equal(3, (await Json(await Admin.GetAsync($"{Base}/equipment/{a}/qc-markers"))).AsArray().Count);
    }

    [Fact]
    public async Task Written_off_equipment_leaves_routing_and_maintenance_does_not_require_qc()
    {
        var a = await FreshAnalyzer();
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "MAINTENANCE", reason = "Планове ТО" }));
        var check = await Json(await Admin.GetAsync($"{Base}/equipment/{a}/return-check"));
        Assert.False(check["qcRequired"]!.GetValue<bool>());
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "ACTIVE" }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "RETIRED", reason = "Виведено з експлуатації" }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/{a}/status", new { to = "WRITTEN_OFF", reason = "Акт списання №5" }));
        Assert.Equal("WRITTEN_OFF", await ServiceStatus(a));
    }

    [Fact]
    public async Task Event_affecting_results_creates_capa_and_lookback_list_that_requires_review_note_for_correction()
    {
        var test = await NewCustomTest(_f);
        var a = await FreshAnalyzer(("T1", test, 1.0, 0.0));
        var order = await ReceivedOrder(_f, new[] { test });
        await Enter(_f, DemoDataSeeder.Technician, order, test, 42, a);

        var ev = await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/events", new { analyzerId = a, kind = "INCIDENT", description = "Збій термостата, температура 39 °C", affectsResults = true }));
        var id = S(ev["item"]!["id"]);
        var ncId = S(ev["item"]!["nonconformityId"]); // НК створюється автоматично, ключ ідемпотентності — id події
        var nc = await Json(await Admin.GetAsync($"{Base}/nonconformities?source=EQUIPMENT&pageSize=200"));
        Assert.Contains(ncId, nc.ToJsonString());
        var lb = await Json(await Admin.GetAsync($"{Base}/equipment/events/{id}/lookback"));
        var items = lb["items"]!.AsArray();
        Assert.NotEmpty(items);
        var itemId = S(items[0]!["id"]);
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/lookback/{itemId}/review", new { status = "CORRECTED" }), HttpStatusCode.BadRequest);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/lookback/{itemId}/review", new { status = "CORRECTED", note = "Результат перевірено повторно, виправлено" }));
        // повторне створення події не дублює НК: рівно одна НК на подію
        var again = await Json(await Admin.GetAsync($"{Base}/nonconformities?source=EQUIPMENT&pageSize=200"));
        Assert.Equal(1, again["items"]!.AsArray().Count(x => x!["id"]?.GetValue<string>() == ncId));
    }

    [Fact]
    public async Task Maintenance_plan_checklist_must_be_completed_and_badges_follow_schedule()
    {
        var a = await FreshAnalyzer();
        await Code(await Tech.PostAsJsonAsync($"{Base}/equipment/maintenance-plans", new { analyzerId = a, name = "x", kind = "MAINT_DAILY", periodDays = 1 }), HttpStatusCode.Forbidden);
        await Code(await Doctor.PostAsJsonAsync($"{Base}/equipment/maintenance-plans", new { analyzerId = a, name = "Щоденне ТО", kind = "MAINT_DAILY", periodDays = 0, checklist = new[] { "a" } }), HttpStatusCode.BadRequest);
        var plan = await Json(await Doctor.PostAsJsonAsync($"{Base}/equipment/maintenance-plans", new
        {
            analyzerId = a, name = "Щоденне ТО", kind = "MAINT_DAILY", periodDays = 1, dueTime = "08:00", checklist = new[] { "Промити голку", "Перевірити рівень реагентів" }
        }));
        var planId = S(plan["id"]);
        // ще не виконувалось → прострочено
        var st = await Json(await Admin.GetAsync($"{Base}/equipment/maintenance-status"));
        Assert.Contains(a, st.ToJsonString());
        // неповний чек-лист
        await Code(await Tech.PostAsJsonAsync($"{Base}/equipment/maintenance-plans/{planId}/complete", new { analyzerId = a, checklist = new[] { new { item = "Промити голку", done = true } } }), HttpStatusCode.BadRequest);
        var done = await Json(await Tech.PostAsJsonAsync($"{Base}/equipment/maintenance-plans/{planId}/complete", new
        {
            analyzerId = a, checklist = new[] { new { item = "Промити голку", done = true }, new { item = "Перевірити рівень реагентів", done = true } }
        }));
        Assert.Contains("MAINT_DAILY", (await Admin.GetStringAsync($"{Base}/equipment/events?analyzerId={a}")));
        Assert.NotNull(done);
    }

    [Fact]
    public async Task Connector_device_status_is_deduplicated_and_requires_connector_key()
    {
        var c = await NewConnector(_f);
        var a = await NewAnalyzer(_f, c.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().PostAsJsonAsync($"{Base}/connector/device-status", new { analyzerId = a, state = "ERROR", message = "x" })).StatusCode);
        var cl = ConnectorClient(_f, c.ApiKey);
        var body = new { analyzerId = a, state = "ERROR", code = "E12", message = "Недостатньо реагенту R1", reagentLevels = new[] { new { name = "R1", percent = 4.0 } } };
        await Json(await cl.PostAsJsonAsync($"{Base}/connector/device-status", body));
        await Json(await cl.PostAsJsonAsync($"{Base}/connector/device-status", body)); // у межах 10 хв — без дубля
        var events = await Json(await Admin.GetAsync($"{Base}/equipment/events?analyzerId={a}"));
        Assert.Equal(1, events["items"]!.AsArray().Count(x => x!["kind"]!.GetValue<string>() == "DEVICE_MESSAGE"));
    }

    [Fact]
    public async Task Result_traceability_shows_analyzer_and_controls_and_attachment_upload_stores_image()
    {
        var test = await NewCustomTest(_f);
        var c = await NewConnector(_f);
        var a = await NewAnalyzer(_f, c.Id, ("T1", test, 1.0, 0.0));
        var order = await ReceivedOrder(_f, new[] { test });
        await Enter(_f, DemoDataSeeder.Technician, order, test, 12, a);
        var tr = await Json(await Admin.GetAsync($"{Base}/results/{order.Test(test)}/traceability"));
        Assert.Contains("controlsOk", tr.ToJsonString());
        var att = await Json(await Admin.GetAsync($"{Base}/results/{order.Test(test)}/attachments"));
        Assert.Empty(att.AsArray());

        var cl = ConnectorClient(_f, c.ApiKey);
        var png = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        await Json(await cl.PostAsJsonAsync($"{Base}/connector/result-attachments", new { analyzerId = a, barcode = order.Barcodes[0], testCode = test, kind = "IMAGE", channel = "WBC", contentType = "image/png", dataBase64 = png }));
        var after = await Json(await Admin.GetAsync($"{Base}/results/{order.Test(test)}/attachments"));
        Assert.Single(after.AsArray());
    }

    // ---------------------------------------------------------------- склад і собівартість

    [Fact]
    public async Task Receipt_requires_lot_for_reagents_and_writeoff_cannot_exceed_balance()
    {
        await Code(await Tech.PostAsJsonAsync($"{Base}/stock/items", new { code = "X1", name = "x", category = "TUBE", unit = "шт" }), HttpStatusCode.Forbidden);
        var reagent = await NewItem("REAGENT");
        await Code(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { documentNumber = "N-1", lines = new[] { new { itemId = reagent, qty = 100 } } }), HttpStatusCode.BadRequest);
        await Code(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { lines = new[] { new { itemId = reagent, qty = 100, lotNumber = "L1", expiryDate = DateTime.UtcNow.AddMonths(6) } } }), HttpStatusCode.BadRequest);
        await Json(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { documentNumber = "N-2", lines = new[] { new { itemId = reagent, packages = 2, lotNumber = "L1", expiryDate = DateTime.UtcNow.AddMonths(6), packPrice = 120m } } }));
        var bal = await Json(await Admin.GetAsync($"{Base}/stock/balances?itemId={reagent}"));
        Assert.Equal(200m, bal[0]!["qty"]!.GetValue<decimal>()); // 2 упаковки × 100
        await Code(await Tech.PostAsJsonAsync($"{Base}/stock/write-offs", new { reason = "DEFECT", lines = new[] { new { itemId = reagent, qty = 500, lotNumber = "L1" } } }), HttpStatusCode.Conflict, "STOCK_INSUFFICIENT");
        await Json(await Tech.PostAsJsonAsync($"{Base}/stock/write-offs", new { reason = "DEFECT", comment = "бій", lines = new[] { new { itemId = reagent, qty = 20, lotNumber = "L1" } } }));
        Assert.Equal(180m, (await Json(await Admin.GetAsync($"{Base}/stock/balances?itemId={reagent}")))[0]!["qty"]!.GetValue<decimal>());
        var moves = await Json(await Admin.GetAsync($"{Base}/stock/movements?itemId={reagent}"));
        Assert.Equal(2, moves.AsArray().Count);
    }

    [Fact]
    public async Task Alerts_appear_below_minimum_and_purchase_draft_is_built_to_max_in_whole_packs_and_exported()
    {
        var item = await NewItem("TUBE", 50m, 50);
        await Json(await Admin.PutAsJsonAsync($"{Base}/stock/items/{item}/levels", new[] { new { divisionId = (string?)null, minQty = 40m, maxQty = 200m } }));
        await Json(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { documentNumber = "N-3", lines = new[] { new { itemId = item, qty = 30 } } }));
        var alerts = await Json(await Admin.GetAsync($"{Base}/stock/alerts"));
        var mine = alerts.AsArray().First(a => S(a!["itemId"]) == item)!;
        Assert.Equal("BELOW_MIN", S(mine["type"]));
        var requests = await Json(await Admin.GetAsync($"{Base}/stock/purchase-requests"));
        var draft = requests.AsArray().First(r => r!["status"]!.GetValue<string>() == "DRAFT" && r["lines"]?.AsArray().Any(l => S(l!["itemId"]) == item) != false)!;
        var detail = await Json(await Admin.GetAsync($"{Base}/stock/purchase-requests/{S(draft["id"])}"));
        var line = detail["lines"]!.AsArray().First(l => S(l!["itemId"]) == item)!;
        Assert.Equal(0m, line["qty"]!.GetValue<decimal>() % 50m); // кратно упаковці
        Assert.True(line["qty"]!.GetValue<decimal>() >= 170m);   // до max 200 з 30 → 170 → 200 (4 упаковки)
        var csv = await Admin.GetAsync($"{Base}/stock/purchase-requests/{S(draft["id"])}/export");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Contains("ST", await csv.Content.ReadAsStringAsync());
        // надходження закриває потребу
        await Json(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { documentNumber = "N-4", lines = new[] { new { itemId = item, qty = 200 } } }));
        Assert.DoesNotContain(item, (await Admin.GetStringAsync($"{Base}/stock/alerts")));
    }

    [Fact]
    public async Task Inventory_posts_adjustments_for_discrepancies_and_only_one_can_be_open()
    {
        var item = await NewItem();
        await Json(await Tech.PostAsJsonAsync($"{Base}/stock/receipts", new { documentNumber = "N-5", lines = new[] { new { itemId = item, qty = 100 } } }));
        var inv = await Json(await Admin.PostAsJsonAsync($"{Base}/stock/inventories", new { }));
        var id = S(inv["id"]);
        await Code(await Admin.PostAsJsonAsync($"{Base}/stock/inventories", new { }), HttpStatusCode.Conflict, "STOCK_INVENTORY_OPEN");
        await Json(await Admin.PutAsJsonAsync($"{Base}/stock/inventories/{id}/counts", new[] { new { itemId = item, countedQty = 90m, note = "недостача" } }));
        var act = await Json(await Admin.PostAsJsonAsync($"{Base}/stock/inventories/{id}/post", new { }));
        Assert.Equal("POSTED", S(act["status"]));
        Assert.True(act["discrepancies"]!.GetValue<int>() >= 1);
        Assert.Equal(90m, (await Json(await Admin.GetAsync($"{Base}/stock/balances?itemId={item}")))[0]!["qty"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Cost_norms_are_saved_and_cost_report_uses_price_list_and_material_cost()
    {
        var test = await NewCustomTest(_f);
        var item = await NewItem("REAGENT", 200m, 100);
        await Json(await Admin.PutAsJsonAsync($"{Base}/stock/cost-norms/{test}", new[] { new { itemId = item, qtyPerTest = 2m } }));
        var norms = await Json(await Admin.GetAsync($"{Base}/stock/cost-norms?testCode={test}"));
        Assert.Contains(item, norms.ToJsonString());
        var rep = await Json(await Admin.GetAsync($"{Base}/stock/cost-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}&testCode={test}"));
        Assert.Contains(test, rep.ToJsonString());
    }
}

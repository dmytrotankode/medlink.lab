using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Програмний РРО (/prro) за протоколом Checkbox (api/v1): вхід касира за PIN і ключем ліцензії каси, зміна, чеки продажу й повернення,
/// X- і Z-звіти. Чек отримує фіскальний номер і посилання на перевірку в кабінеті ДПС.
/// </summary>
public static class PrroModule
{
    private const int DpsDelayMs = 400;

    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/prro/api/v1");

        g.MapPost("/cashier/signinPinCode", async (SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            var license = r.Headers["X-License-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(license) || (o.Prro.LicenseKeys.Count > 0 && !o.Prro.LicenseKeys.Contains(license)))
                return Error(HttpStatusCode.Forbidden, "Невірний ключ ліцензії каси");
            var body = await PayModule.ReadJsonAsync(r);
            var pin = body?["pin_code"]?.ToString();
            if (string.IsNullOrWhiteSpace(pin) || (!string.IsNullOrEmpty(o.Prro.PinCode) && pin != o.Prro.PinCode))
                return Error(HttpStatusCode.Unauthorized, "Невірний PIN-код касира");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            lock (store.Gate) store.State.PrroTokens[token] = license;
            store.Touch();
            return Results.Json(new { type = "bearer", token_type = "bearer", access_token = token });
        });

        g.MapGet("/cashier/shift", (SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is not { } lic) return Unauthorized();
            lock (store.Gate)
            {
                var s = Current(store, lic);
                return s == null ? Results.Content("null", "application/json") : Results.Json(ShiftDto(store, s));
            }
        });

        g.MapPost("/shifts", (SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is not { } lic) return Unauthorized();
            lock (store.Gate)
            {
                if (Current(store, lic) is { } open)
                    return Status(open) == "CREATED" ? Results.Json(ShiftDto(store, open), statusCode: 202) : Error(HttpStatusCode.BadRequest, $"Касир уже працює зі зміною {open.Id}");
                var now = DateTime.UtcNow;
                var s = new PrroShift { Id = Guid.NewGuid().ToString(), LicenseKey = lic, Serial = store.State.PrroShifts.Values.Count(x => x.LicenseKey == lic) + 1, CreatedAt = now, OpenedAt = now.AddMilliseconds(DpsDelayMs) };
                store.State.PrroShifts[s.Id] = s;
                store.Touch();
                return Results.Json(ShiftDto(store, s), statusCode: 202);
            }
        });

        g.MapGet("/shifts/{id}", (string id, SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is null) return Unauthorized();
            lock (store.Gate) return store.State.PrroShifts.TryGetValue(id, out var s) ? Results.Json(ShiftDto(store, s)) : Error(HttpStatusCode.NotFound, "Зміну не знайдено");
        });

        g.MapPost("/shifts/close", (SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is not { } lic) return Unauthorized();
            lock (store.Gate)
            {
                var s = Current(store, lic);
                if (s == null || Status(s) != "OPENED") return Error(HttpStatusCode.BadRequest, "Немає відкритої зміни");
                if (store.State.PrroDpsOffline)
                    return Error(HttpStatusCode.ServiceUnavailable, "ДПС недоступна: Z-звіт можна сформувати після відновлення зв'язку й передачі офлайн-чеків");
                Close(store, s);
                return Results.Json(ShiftDto(store, s), statusCode: 202);
            }
        });

        g.MapPost("/reports", (SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is not { } lic) return Unauthorized();
            lock (store.Gate)
            {
                var s = Current(store, lic);
                if (s == null || Status(s) != "OPENED") return Error(HttpStatusCode.BadRequest, "Немає відкритої зміни");
                var x = BuildReport(store, s, "X");
                store.State.PrroReports[x.Id] = x;
                store.Touch();
                return Results.Json(ReportDto(x));
            }
        });

        g.MapGet("/reports/{id}", (string id, SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is null) return Unauthorized();
            lock (store.Gate) return store.State.PrroReports.TryGetValue(id, out var x) ? Results.Json(ReportDto(x)) : Error(HttpStatusCode.NotFound, "Звіт не знайдено");
        });

        g.MapPost("/receipts/sell", async (SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is not { } lic) return Unauthorized();
            var body = await PayModule.ReadJsonAsync(r);
            if (body?["goods"] is not JsonArray goods || goods.Count == 0) return Error((HttpStatusCode)422, "Чек має містити хоча б один товар (goods)");
            long total = 0; var returns = 0;
            foreach (var item in goods)
            {
                var price = Long(item?["good"]?["price"]); var qty = Long(item?["quantity"]);
                if (price <= 0 || qty <= 0 || string.IsNullOrWhiteSpace(item?["good"]?["name"]?.ToString())) return Error((HttpStatusCode)422, "Товар має містити назву, ціну й кількість");
                total += price * qty / 1000;
                if (item?["is_return"]?.GetValue<bool>() == true) returns++;
            }
            if (returns != 0 && returns != goods.Count) return Error((HttpStatusCode)422, "Продаж і повернення в одному чеку не допускаються");
            var paid = (body["payments"] as JsonArray ?? new JsonArray()).Sum(p => Long(p?["value"]));
            if (paid != total) return Error((HttpStatusCode)422, $"Сума оплат {paid / 100m:0.00} не дорівнює сумі чека {total / 100m:0.00}");
            var id = body["id"]?.ToString();
            if (id != null && !Guid.TryParse(id, out _)) return Error((HttpStatusCode)422, "Ідентифікатор чека має бути UUID");
            lock (store.Gate)
            {
                if (id != null && store.State.PrroReceipts.TryGetValue(id, out var existing)) return Results.Json(ReceiptDto(o, existing));
                var s = Current(store, lic);
                if (s == null || Status(s) != "OPENED") return Error(HttpStatusCode.BadRequest, "Зміну не відкрито");
                if (Overdue(o, s)) return Error(HttpStatusCode.BadRequest, $"Зміна №{s.Serial} триває понад {o.Prro.MaxShiftHours} год — закрийте її (Z-звіт) і відкрийте нову");
                store.State.PrroSerial++;
                var now = DateTime.UtcNow;
                // ДПС недоступна (перемикач оператора) — чек офлайн до відновлення зв'язку; сценарій «частково» — офлайн-чек, що фіскалізується за OfflineDelaySeconds.
                var partial = r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Partial };
                var offline = store.State.PrroDpsOffline || partial;
                var rc = new PrroReceipt
                {
                    Id = id ?? Guid.NewGuid().ToString(), ShiftId = s.Id, Type = returns > 0 ? "RETURN" : "SELL", Serial = store.State.PrroSerial, CreatedAt = now,
                    FiscalDate = store.State.PrroDpsOffline ? null : now.AddMilliseconds(partial ? Math.Max(1, o.Prro.OfflineDelaySeconds) * 1000 : DpsDelayMs),
                    TotalSum = total, Goods = goods.ToJsonString(), PaymentsJson = body["payments"]?.ToJsonString(), Offline = offline,
                    FiscalCode = $"{now:yyMMdd}{RandomNumberGenerator.GetInt32(1000000, 9999999)}"
                };
                store.State.PrroReceipts[rc.Id] = rc;
                store.Touch();
                return Results.Json(ReceiptDto(o, rc), statusCode: 201);
            }
        });

        g.MapGet("/receipts/{id}", (string id, SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (License(store, r) is null) return Unauthorized();
            lock (store.Gate) return store.State.PrroReceipts.TryGetValue(id, out var rc) ? Results.Json(ReceiptDto(o, rc)) : Error(HttpStatusCode.NotFound, "Чек не знайдено");
        });

        // Сторінка перевірки чека за QR (як кабінет ДПС).
        app.MapGet("/prro/check", (string? id, SandboxOptions o, SandboxStore store) =>
        {
            PrroReceipt? rc;
            lock (store.Gate) rc = store.State.PrroReceipts.Values.FirstOrDefault(x => x.FiscalCode == id);
            var text = rc == null ? "Чек не знайдено" : $"Чек №{rc.FiscalCode}, ПРРО {o.Prro.FiscalNumber}, {(rc.Type == "RETURN" ? "повернення" : "продаж")} {rc.TotalSum / 100m:0.00} грн, {rc.FiscalDate:dd.MM.yyyy HH:mm:ss}";
            return Results.Content($"<!doctype html><meta charset=utf-8><title>Перевірка чека</title><p style=\"font-family:sans-serif\">{WebUtility.HtmlEncode(text)}</p>", "text/html; charset=utf-8");
        });
    }

    private static string Status(PrroShift s)
    {
        var now = DateTime.UtcNow;
        if (s.ClosedAt != null) return s.ClosedAt <= now ? "CLOSED" : "CLOSING";
        return s.OpenedAt <= now ? "OPENED" : "CREATED";
    }

    private static PrroShift? Current(SandboxStore store, string license) =>
        store.State.PrroShifts.Values.Where(s => s.LicenseKey == license && Status(s) != "CLOSED").OrderByDescending(s => s.CreatedAt).FirstOrDefault();

    private static PrroReport BuildReport(SandboxStore store, PrroShift s, string kind)
    {
        var receipts = store.State.PrroReceipts.Values.Where(x => x.ShiftId == s.Id).ToList();
        long Pay(string type) => receipts.Sum(x => (JsonNode.Parse(x.PaymentsJson ?? "[]") as JsonArray ?? new JsonArray()).Where(p => p?["type"]?.ToString() == type).Sum(p => Long(p?["value"])) * (x.Type == "RETURN" ? -1 : 1));
        store.State.PrroSerial++;
        return new PrroReport
        {
            Id = Guid.NewGuid().ToString(), ShiftId = s.Id, Kind = kind, Serial = store.State.PrroSerial, CreatedAt = DateTime.UtcNow,
            FiscalCode = kind == "Z" ? $"Z{DateTime.UtcNow:yyMMdd}{RandomNumberGenerator.GetInt32(100000, 999999)}" : null,
            SellSum = receipts.Where(x => x.Type == "SELL").Sum(x => x.TotalSum), ReturnSum = receipts.Where(x => x.Type == "RETURN").Sum(x => x.TotalSum),
            SellReceipts = receipts.Count(x => x.Type == "SELL"), ReturnReceipts = receipts.Count(x => x.Type == "RETURN"), CashSum = Pay("CASH"), CashlessSum = Pay("CASHLESS")
        };
    }

    private static object ShiftDto(SandboxStore store, PrroShift s) => new
    {
        id = s.Id, serial = s.Serial, status = Status(s), opened_at = s.OpenedAt?.ToString("o"), closed_at = s.ClosedAt?.ToString("o"),
        z_report = s.ZReportId != null && store.State.PrroReports.TryGetValue(s.ZReportId, out var z) ? ReportDto(z) : null
    };

    private static object ReportDto(PrroReport x) => new
    {
        id = x.Id, serial = x.Serial, is_z_report = x.Kind == "Z", fiscal_code = x.FiscalCode, created_at = x.CreatedAt.ToString("o"),
        sell_receipts_count = x.SellReceipts, return_receipts_count = x.ReturnReceipts, sell_sum = x.SellSum, return_sum = x.ReturnSum,
        payments = new[] { new { type = "CASH", sell_sum = Math.Max(0, x.CashSum) }, new { type = "CASHLESS", sell_sum = Math.Max(0, x.CashlessSum) } }
    };

    public static bool Fiscalized(PrroReceipt rc) => rc.FiscalDate != null && rc.FiscalDate <= DateTime.UtcNow;

    /// <summary>Зміна триває довше, ніж дозволено (Sandbox:Prro:MaxShiftHours; 0 — без обмеження).</summary>
    public static bool Overdue(SandboxOptions o, PrroShift s) =>
        o.Prro.MaxShiftHours > 0 && s.ClosedAt == null && s.OpenedAt is { } at && DateTime.UtcNow - at > TimeSpan.FromHours(o.Prro.MaxShiftHours);

    /// <summary>Закриття зміни з Z-звітом (касир через API або примусово оператором пульту).</summary>
    public static PrroReport Close(SandboxStore store, PrroShift s)
    {
        var z = BuildReport(store, s, "Z");
        store.State.PrroReports[z.Id] = z;
        s.ZReportId = z.Id; s.ClosedAt = DateTime.UtcNow.AddMilliseconds(DpsDelayMs);
        store.Touch();
        return z;
    }

    /// <summary>Зв'язок з ДПС відновлено: офлайн-чеки фіскалізуються (тим самим фіскальним номером, позначка is_offline).</summary>
    public static int DeliverOffline(SandboxStore store)
    {
        var now = DateTime.UtcNow;
        var pending = store.State.PrroReceipts.Values.Where(x => x.FiscalDate == null).ToList();
        foreach (var rc in pending) rc.FiscalDate = now.AddMilliseconds(DpsDelayMs);
        store.Touch();
        return pending.Count;
    }

    public static string StatusOf(PrroShift s) => Status(s);

    public static object ReceiptDto(SandboxOptions o, PrroReceipt rc)
    {
        var done = Fiscalized(rc);
        return new
        {
            id = rc.Id, type = rc.Type, status = done ? "DONE" : "CREATED", is_offline = rc.Offline, serial = rc.Serial, total_sum = rc.TotalSum, shift_id = rc.ShiftId,
            fiscal_code = done ? rc.FiscalCode : null, fiscal_date = done ? rc.FiscalDate?.ToString("o") : null,
            tax_url = done ? TaxUrl(o, rc) : null, goods = JsonNode.Parse(rc.Goods ?? "[]"), payments = JsonNode.Parse(rc.PaymentsJson ?? "[]")
        };
    }

    public static string TaxUrl(SandboxOptions o, PrroReceipt rc) =>
        $"{o.Prro.CheckBaseUrl}?fn={o.Prro.FiscalNumber}&id={rc.FiscalCode}&date={rc.FiscalDate:yyyyMMdd}&time={rc.FiscalDate:HHmmss}&sm={(rc.TotalSum / 100m).ToString("0.00", CultureInfo.InvariantCulture)}";

    private static string? License(SandboxStore store, HttpRequest r)
    {
        var auth = r.Headers.Authorization.FirstOrDefault();
        if (auth == null || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
        lock (store.Gate) return store.State.PrroTokens.TryGetValue(auth[7..].Trim(), out var lic) ? lic : null;
    }

    private static long Long(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out var l) ? l : n is JsonValue d && d.TryGetValue<decimal>(out var m) ? (long)m : long.TryParse(n?.ToString(), out var p) ? p : 0;

    private static IResult Unauthorized() => Error(HttpStatusCode.Unauthorized, "Not authenticated");

    public static IResult Error(HttpStatusCode code, string message) => Results.Json(new { message, detail = message }, statusCode: (int)code);
}

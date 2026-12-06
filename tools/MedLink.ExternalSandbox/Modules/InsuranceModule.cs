using System.Net;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Страхова компанія (/insurance/v1; ІНГО та інші) за проєктом загального API: перевірка поліса, гарантійний лист (погодження послуг),
/// реєстр наданих послуг і акт. Автентифікація — заголовок Client-Token.
/// </summary>
public static class InsuranceModule
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/insurance/v1");

        g.MapPost("/policies/check", async (HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            var body = await PayModule.ReadJsonAsync(r);
            var number = body?["policyNumber"]?.ToString()?.Trim();
            if (string.IsNullOrEmpty(number)) return Error(HttpStatusCode.BadRequest, "POLICY_NUMBER_REQUIRED", "Вкажіть номер поліса");
            DateTime.TryParse(body?["onDate"]?.ToString(), out var onDate);
            lock (store.Gate) return Results.Json(Check(store.State, number, onDate == default ? DateTime.UtcNow : onDate));
        });

        g.MapPost("/guarantees", async (HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (Denied(r, o) is { } d) return d;
            var body = await PayModule.ReadJsonAsync(r);
            var externalRef = body?["externalRef"]?.ToString();
            var policy = body?["policyNumber"]?.ToString();
            if (string.IsNullOrWhiteSpace(externalRef)) return Error(HttpStatusCode.BadRequest, "EXTERNAL_REF_REQUIRED", "Вкажіть ідентифікатор запиту клініки (externalRef)");
            if (string.IsNullOrWhiteSpace(policy)) return Error(HttpStatusCode.BadRequest, "POLICY_NUMBER_REQUIRED", "Вкажіть номер поліса");
            if (body?["services"] is not JsonArray services || services.Count == 0) return Error(HttpStatusCode.BadRequest, "SERVICES_REQUIRED", "Вкажіть послуги для погодження");
            lock (store.Gate)
            {
                if (store.State.Guarantees.Values.FirstOrDefault(x => x.ExternalRef == externalRef) is { } existing) return Results.Json(GuaranteeDto(existing));
                var now = DateTime.UtcNow;
                var sd = engine.Resolve("insurance", "guarantee.decision");
                var sc = PendingScenario.Of(sd);
                var gr = new GuaranteeRec
                {
                    Id = Guid.NewGuid().ToString(), ExternalRef = externalRef, PolicyNumber = policy.Trim(), PatientName = body["patient"]?["name"]?.ToString(), BirthDate = body["patient"]?["birthDate"]?.ToString(),
                    Services = services.Select(s => new GuaranteeService { Code = s?["code"]?.ToString() ?? "", Name = s?["name"]?.ToString() ?? "", Amount = Dec(s?["amount"]) }).ToList(),
                    CreatedAt = now, UpdatedAt = now, Scenario = sc,
                    DecideAt = sc?.Hold == true ? null : o.Insurance.DecisionSeconds > 0 || sd.DelayMs > 0 ? now.AddSeconds(Math.Max(0, o.Insurance.DecisionSeconds)).AddMilliseconds(sd.DelayMs) : sc != null ? now : null
                };
                store.State.Guarantees[gr.Id] = gr;
                store.Touch();
                return Results.Json(GuaranteeDto(gr), statusCode: 202);
            }
        });

        g.MapGet("/guarantees/{id}", (string id, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            lock (store.Gate) return store.State.Guarantees.TryGetValue(id, out var gr) ? Results.Json(GuaranteeDto(gr)) : Error(HttpStatusCode.NotFound, "NOT_FOUND", "Гарантійний запит не знайдено");
        });

        g.MapGet("/guarantees", (DateTime? updated_since, string? status, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            lock (store.Gate)
                return Results.Json(new
                {
                    items = store.State.Guarantees.Values.Where(x => (updated_since == null || x.UpdatedAt >= updated_since) && (status == null || x.Status == status))
                        .OrderBy(x => x.UpdatedAt).Take(500).Select(GuaranteeDto)
                });
        });

        // Рішення оператора страхової (службова сторінка /sandbox).
        g.MapPost("/guarantees/{id}/decision", async (string id, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            var body = await PayModule.ReadJsonAsync(r);
            lock (store.Gate)
            {
                if (!store.State.Guarantees.TryGetValue(id, out var gr)) return Error(HttpStatusCode.NotFound, "NOT_FOUND", "Гарантійний запит не знайдено");
                if (gr.Status != "PENDING") return Error(HttpStatusCode.Conflict, "ALREADY_DECIDED", "Рішення вже ухвалено");
                var decision = body?["decision"]?.ToString()?.ToUpperInvariant();
                if (decision == "REJECTED") Reject(gr, body?["reasonCode"]?.ToString() ?? "OTHER", body?["reasonText"]?.ToString() ?? "Відмовлено страховою");
                else Decide(store.State, o, gr, partial: decision == "PARTIAL");
                store.Touch();
                return Results.Json(GuaranteeDto(gr));
            }
        });

        g.MapPost("/registries", async (HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (Denied(r, o) is { } d) return d;
            var body = await PayModule.ReadJsonAsync(r);
            var number = body?["number"]?.ToString();
            if (string.IsNullOrWhiteSpace(number)) return Error(HttpStatusCode.BadRequest, "NUMBER_REQUIRED", "Вкажіть номер реєстру");
            if (body?["lines"] is not JsonArray lines || lines.Count == 0) return Error(HttpStatusCode.BadRequest, "LINES_REQUIRED", "Реєстр не містить послуг");
            lock (store.Gate)
            {
                if (store.State.Registries.Values.FirstOrDefault(x => x.Number == number) is { } existing) return Results.Json(RegistryDto(existing));
                var now = DateTime.UtcNow;
                var sd = engine.Resolve("insurance", "registry.process");
                var sc = PendingScenario.Of(sd);
                var reg = new RegistryRec
                {
                    Id = Guid.NewGuid().ToString(), Number = number, PayerCode = body["payerCode"]?.ToString(), CreatedAt = now, Scenario = sc,
                    ProcessAt = sc?.Hold == true ? null : now.AddSeconds(Math.Max(0, o.Insurance.RegistrySeconds)).AddMilliseconds(sd.DelayMs),
                    PeriodFrom = DateTime.TryParse(body["periodFrom"]?.ToString(), out var pf) ? pf : null, PeriodTo = DateTime.TryParse(body["periodTo"]?.ToString(), out var pt) ? pt : null,
                    Lines = lines.Select((l, i) => new RegistryLine
                    {
                        LineId = l?["lineId"]?.ToString() ?? (i + 1).ToString(), OrderNumber = l?["orderNumber"]?.ToString(), PolicyNumber = l?["policyNumber"]?.ToString(),
                        AuthorizationNumber = l?["authorizationNumber"]?.ToString(), ServiceCode = l?["serviceCode"]?.ToString() ?? "", ServiceName = l?["serviceName"]?.ToString(),
                        PerformedAt = DateTime.TryParse(l?["performedAt"]?.ToString(), out var pa) ? pa : null, Amount = Dec(l?["amount"])
                    }).ToList()
                };
                reg.TotalAmount = reg.Lines.Sum(l => l.Amount);
                store.State.Registries[reg.Id] = reg;
                store.Touch();
                return Results.Json(RegistryDto(reg), statusCode: 202);
            }
        });

        g.MapGet("/registries/{id}", (string id, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            lock (store.Gate) return store.State.Registries.TryGetValue(id, out var reg) ? Results.Json(RegistryDto(reg)) : Error(HttpStatusCode.NotFound, "NOT_FOUND", "Реєстр не знайдено");
        });

        g.MapGet("/registries/{id}/act", (string id, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            lock (store.Gate)
            {
                if (!store.State.Registries.TryGetValue(id, out var reg)) return Error(HttpStatusCode.NotFound, "NOT_FOUND", "Реєстр не знайдено");
                if (reg.ActNumber == null) return Error(HttpStatusCode.Conflict, "NOT_READY", "Акт ще не сформовано");
                return Results.Json(new
                {
                    actNumber = reg.ActNumber, actDate = reg.ActDate, registryNumber = reg.Number, totalAmount = reg.TotalAmount, acceptedAmount = reg.AcceptedAmount,
                    disputedLines = reg.Lines.Where(l => l.DisputeCode != null).Select(l => new { l.LineId, l.ServiceCode, l.Amount, reasonCode = l.DisputeCode, reasonText = l.DisputeText })
                });
            }
        });
    }

    public static object Check(SandboxState s, string number, DateTime on)
    {
        if (!s.Policies.TryGetValue(number, out var p))
            return new { policyNumber = number, status = "NOT_FOUND", checkedAt = DateTime.UtcNow };
        var status = p.Blocked ? "BLOCKED" : on.Date < p.ValidFrom.Date || on.Date > p.ValidTo.Date ? "EXPIRED" : "VALID";
        return new
        {
            policyNumber = p.Number, status, insurer = p.Insurer, programCode = p.ProgramCode, programName = p.ProgramName,
            validFrom = p.ValidFrom.ToString("yyyy-MM-dd"), validTo = p.ValidTo.ToString("yyyy-MM-dd"), franchiseAmount = p.FranchiseAmount, checkedAt = DateTime.UtcNow
        };
    }

    private static string PolicyStatus(SandboxState s, string number, DateTime on) =>
        !s.Policies.TryGetValue(number, out var p) ? "NOT_FOUND" : p.Blocked ? "BLOCKED" : on.Date < p.ValidFrom.Date || on.Date > p.ValidTo.Date ? "EXPIRED" : "VALID";

    public static void Reject(GuaranteeRec gr, string code, string text)
    {
        gr.Status = "REJECTED"; gr.ReasonCode = code; gr.ReasonText = text; gr.UpdatedAt = DateTime.UtcNow; gr.DecideAt = null;
        foreach (var sv in gr.Services) sv.Approved = false;
    }

    /// <summary>Рішення за правилами: поліс чинний, послуга в межах ліміту програми. partial — погоджується лише перша половина послуг.</summary>
    public static void Decide(SandboxState s, SandboxOptions o, GuaranteeRec gr, bool partial = false)
    {
        gr.DecideAt = null;
        var ps = PolicyStatus(s, gr.PolicyNumber, DateTime.UtcNow);
        if (ps != "VALID") { Reject(gr, "POLICY_" + ps, ps switch { "EXPIRED" => "Поліс не діє на дату звернення", "BLOCKED" => "Поліс заблоковано", _ => "Поліс не знайдено" }); return; }
        var half = Math.Max(1, (gr.Services.Count + 1) / 2);
        for (var i = 0; i < gr.Services.Count; i++) gr.Services[i].Approved = gr.Services[i].Amount <= o.Insurance.ServiceLimit && (!partial || i < half || gr.Services.Count == 1);
        if (!gr.Services.Any(x => x.Approved == true)) { Reject(gr, "SERVICE_NOT_COVERED", "Послуги не покриваються програмою страхування"); return; }
        s.Counter++;
        gr.Status = "APPROVED";
        gr.AuthorizationNumber = $"ГЛ-{DateTime.UtcNow:yy}-{s.Counter:000000}";
        gr.FranchiseAmount = s.Policies[gr.PolicyNumber].FranchiseAmount;
        gr.ApprovedAmount = gr.Services.Where(x => x.Approved == true).Sum(x => x.Amount);
        gr.ValidTo = DateTime.UtcNow.Date.AddDays(30);
        gr.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Рішення оператора по кожній послузі: погоджено лише позначені (решта — з причиною). Нічого не позначено — відмова.</summary>
    public static void DecideServices(SandboxState s, GuaranteeRec gr, ISet<int> approved, string? reason)
    {
        if (approved.Count == 0) { Reject(gr, "SERVICE_NOT_COVERED", string.IsNullOrWhiteSpace(reason) ? "Послуги не погоджено лікарем-експертом страхової" : reason.Trim()); return; }
        for (var i = 0; i < gr.Services.Count; i++) gr.Services[i].Approved = approved.Contains(i);
        s.Counter++;
        gr.Status = "APPROVED"; gr.DecideAt = null;
        gr.AuthorizationNumber = $"ГЛ-{DateTime.UtcNow:yy}-{s.Counter:000000}";
        gr.FranchiseAmount = s.Policies.TryGetValue(gr.PolicyNumber, out var pol) ? pol.FranchiseAmount : 0m;
        gr.ApprovedAmount = gr.Services.Where(x => x.Approved == true).Sum(x => x.Amount);
        gr.ValidTo = DateTime.UtcNow.Date.AddDays(30);
        if (gr.Services.Any(x => x.Approved != true)) { gr.ReasonCode = "PARTIALLY_APPROVED"; gr.ReasonText = string.IsNullOrWhiteSpace(reason) ? "Частину послуг не погоджено лікарем-експертом" : reason.Trim(); }
        gr.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Оператор страхової оскаржує рядок реєстру до обробки (рядок не ввійде в акт); повторне натискання знімає спір.</summary>
    public static bool Dispute(RegistryRec reg, string lineId, string? reason)
    {
        if (reg.Status != "RECEIVED" || reg.Lines.FirstOrDefault(l => l.LineId == lineId) is not { } l) return false;
        if (l.DisputeCode != null) { l.DisputeCode = null; l.DisputeText = null; return true; }
        l.DisputeCode = "SERVICE_DISPUTED"; l.DisputeText = string.IsNullOrWhiteSpace(reason) ? "Послугу оскаржено експертом страхової" : reason.Trim();
        return true;
    }

    public static void Tick(SandboxStore store, SandboxOptions o)
    {
        var now = DateTime.UtcNow;
        lock (store.Gate)
        {
            var s = store.State;
            foreach (var gr in s.Guarantees.Values.Where(x => x.Status == "PENDING" && x.DecideAt <= now))
            {
                switch (gr.Scenario?.Outcome)
                {
                    case ScenarioOutcomes.Reject: Reject(gr, "EXPERT_REJECTED", gr.Scenario.Message ?? "Відмовлено лікарем-експертом страхової: послуга не відповідає діагнозу"); break;
                    case ScenarioOutcomes.Error or ScenarioOutcomes.Down: Reject(gr, "PROCESSING_ERROR", gr.Scenario.Message ?? "Запит не оброблено: помилка системи страхової, надішліть повторно"); break;
                    default: Decide(s, o, gr, partial: gr.Scenario?.Outcome == ScenarioOutcomes.Partial); break;
                }
                store.Touch();
            }
            foreach (var reg in s.Registries.Values.Where(x => x.Status == "RECEIVED" && x.ProcessAt <= now))
            {
                var approved = s.Guarantees.Values.Where(x => x.Status == "APPROVED").Select(x => x.AuthorizationNumber).ToHashSet();
                for (var i = 0; i < reg.Lines.Count; i++)
                {
                    var l = reg.Lines[i];
                    if (reg.Scenario?.Outcome is ScenarioOutcomes.Reject or ScenarioOutcomes.Error) { l.DisputeCode = "REGISTRY_REJECTED"; l.DisputeText = reg.Scenario.Message ?? "Реєстр не прийнято: розбіжність із даними страхової"; }
                    else if (l.DisputeCode != null) { } // оскаржено оператором пульту
                    else if (reg.Scenario?.Outcome == ScenarioOutcomes.Partial && i == 0) { l.DisputeCode = "SERVICE_DISPUTED"; l.DisputeText = reg.Scenario.Message ?? "Послугу оскаржено експертом страхової"; }
                    else if (l.Amount <= 0) { l.DisputeCode = "AMOUNT_INVALID"; l.DisputeText = "Сума послуги має бути більшою за 0"; }
                    else if (!string.IsNullOrEmpty(l.AuthorizationNumber) && !approved.Contains(l.AuthorizationNumber)) { l.DisputeCode = "GUARANTEE_NOT_FOUND"; l.DisputeText = "Гарантійний лист не знайдено"; }
                    else if (!string.IsNullOrEmpty(l.PolicyNumber) && PolicyStatus(s, l.PolicyNumber, l.PerformedAt ?? now) is var st && st != "VALID") { l.DisputeCode = "POLICY_" + st; l.DisputeText = "Поліс не діяв на дату послуги"; }
                }
                s.Counter++;
                reg.AcceptedAmount = reg.Lines.Where(l => l.DisputeCode == null).Sum(l => l.Amount);
                reg.Status = reg.Lines.Any(l => l.DisputeCode != null) ? (reg.AcceptedAmount > 0 ? "PARTIALLY_ACCEPTED" : "REJECTED") : "ACCEPTED";
                reg.ActNumber = $"АКТ-{now:yyMM}-{s.Counter:00000}";
                reg.ActDate = now;
                store.Touch();
            }
        }
    }

    public static object GuaranteeDto(GuaranteeRec g) => new
    {
        guaranteeId = g.Id, externalRef = g.ExternalRef, policyNumber = g.PolicyNumber, status = g.Status, authorizationNumber = g.AuthorizationNumber,
        franchiseAmount = g.FranchiseAmount, approvedAmount = g.ApprovedAmount, validTo = g.ValidTo?.ToString("yyyy-MM-dd"), reasonCode = g.ReasonCode, reasonText = g.ReasonText,
        services = g.Services.Select(s => new { s.Code, s.Name, s.Amount, s.Approved }), createdAt = g.CreatedAt, updatedAt = g.UpdatedAt
    };

    public static object RegistryDto(RegistryRec r) => new
    {
        registryId = r.Id, number = r.Number, status = r.Status, totalAmount = r.TotalAmount, acceptedAmount = r.AcceptedAmount, linesCount = r.Lines.Count,
        actNumber = r.ActNumber, actDate = r.ActDate, disputedLines = r.Lines.Count(l => l.DisputeCode != null), createdAt = r.CreatedAt
    };

    private static decimal Dec(JsonNode? n) => n is JsonValue v && v.TryGetValue<decimal>(out var d) ? d : decimal.TryParse(n?.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 0m;

    private static IResult? Denied(HttpRequest r, SandboxOptions o)
    {
        var t = r.Headers["Client-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(t) || (o.Insurance.ClientTokens.Count > 0 && !o.Insurance.ClientTokens.Any(x => PayModule.FixedEquals(x, t))))
            return Error(HttpStatusCode.Unauthorized, "UNAUTHORIZED", "Невірний Client-Token");
        return null;
    }

    private static IResult Error(HttpStatusCode code, string c, string message) => Results.Json(new { code = c, message }, statusCode: (int)code);
}

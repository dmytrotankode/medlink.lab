using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Бухгалтерія (/accounting): приймає пакет обміну XML (структура в стилі BAS EnterpriseData: Header + Body/Document)
/// або CSV-реєстр, перевіряє документи, проводить їх (рахунки плану рахунків України) і повертає номер проведення.
/// </summary>
public static class AccountingModule
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/accounting/api/v1");

        g.MapPost("/packages", async (HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (Denied(r, o) is { } d) return d;
            using var reader = new StreamReader(r.Body, Encoding.UTF8);
            var text = await reader.ReadToEndAsync();
            var isCsv = r.ContentType?.Contains("csv", StringComparison.OrdinalIgnoreCase) == true;
            var pkg = isCsv ? ParseCsv(text) : ParseXml(text);
            lock (store.Gate)
            {
                if (pkg.SourceNumber != null && store.State.Packages.Values.FirstOrDefault(x => x.SourceNumber == pkg.SourceNumber && x.Status != "REJECTED") is { } existing)
                    return Results.Json(Dto(existing));
                var now = DateTime.UtcNow;
                pkg.Id = Guid.NewGuid().ToString(); pkg.CreatedAt = now;
                if (pkg.Errors.Count > 0) pkg.Status = "REJECTED";
                else
                {
                    var sd = engine.Resolve("accounting", "post");
                    pkg.Scenario = PendingScenario.Of(sd);
                    pkg.PostAt = pkg.Scenario?.Hold == true ? null : now.AddSeconds(Math.Max(0, o.Accounting.PostSeconds)).AddMilliseconds(sd.DelayMs);
                }
                store.State.Packages[pkg.Id] = pkg;
                store.Touch();
                return Results.Json(Dto(pkg), statusCode: pkg.Status == "REJECTED" ? 422 : 202);
            }
        });

        g.MapGet("/packages/{id}", (string id, HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (Denied(r, o) is { } d) return d;
            lock (store.Gate) return store.State.Packages.TryGetValue(id, out var p) ? Results.Json(Dto(p)) : Results.Json(new { code = "NOT_FOUND", message = "Пакет не знайдено" }, statusCode: 404);
        });
    }

    public static void Tick(SandboxStore store, SandboxOptions o)
    {
        var now = DateTime.UtcNow;
        lock (store.Gate)
            foreach (var p in store.State.Packages.Values.Where(x => x.Status == "RECEIVED" && x.PostAt <= now))
            {
                switch (p.Scenario?.Outcome)
                {
                    case ScenarioOutcomes.Reject: Refuse(p, p.Scenario.Message ?? "Контрагента не знайдено в довіднику бухгалтерії"); break;
                    case ScenarioOutcomes.Partial: Refuse(p, p.Scenario.Message ?? "Повернуто на доопрацювання: суми оплат не збігаються з реалізацією"); break;
                    case ScenarioOutcomes.Error or ScenarioOutcomes.Down: Refuse(p, p.Scenario.Message ?? "Помилка проведення в обліковій системі"); break;
                    default:
                        if (UnknownCounterparty(o, p) is { } unknown) Refuse(p, $"Контрагента «{unknown}» не знайдено в довіднику бухгалтерії");
                        else Post(store.State, p);
                        break;
                }
                store.Touch();
            }
    }

    /// <summary>Перший контрагент пакета, якого «немає» в довіднику бухгалтерії (Sandbox:Accounting:UnknownCounterparties або код із префіксом UNKNOWN).</summary>
    public static string? UnknownCounterparty(SandboxOptions o, AccountingPackage p) =>
        p.Documents.Select(d => d.Counterparty).FirstOrDefault(c => !string.IsNullOrEmpty(c)
            && (c.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase) || o.Accounting.UnknownCounterparties.Contains(c, StringComparer.OrdinalIgnoreCase)));

    public static void Post(SandboxState s, AccountingPackage p)
    {
        var now = DateTime.UtcNow;
        s.Counter++;
        p.Status = "POSTED"; p.PostedAt = now; p.PostAt = null; p.JournalNumber = $"ЖО-{now:yyMM}-{s.Counter:000000}";
    }

    /// <summary>Бухгалтер повертає вже проведений пакет на доопрацювання: проведення сторнується, пакет REJECTED з причиною.</summary>
    public static void ReturnPosted(AccountingPackage p, string reason)
    {
        p.Status = "REJECTED"; p.ReversedJournalNumber = p.JournalNumber; p.JournalNumber = null; p.PostAt = null;
        p.Errors.Add($"Повернуто на доопрацювання після проведення ({p.ReversedJournalNumber} сторновано): {reason}");
    }

    public static void Refuse(AccountingPackage p, string reason)
    {
        p.Status = "REJECTED"; p.PostAt = null; p.Errors.Add(reason);
    }

    public static object Dto(AccountingPackage p) => new
    {
        packageId = p.Id, sourceNumber = p.SourceNumber, format = p.Format, status = p.Status, documentsCount = p.Documents.Count, amount = p.Amount,
        journalNumber = p.JournalNumber, postedAt = p.PostedAt, errors = p.Errors,
        postings = p.Status == "POSTED" ? p.Documents.Select(x => new { x.Kind, x.Number, x.Amount, debit = x.Debit, credit = x.Credit }) : null
    };

    private static (string Debit, string Credit) Accounts(string kind, string? method) => kind switch
    {
        "РеалізаціяПослуг" => ("361", "703"),
        "ОплатаВідПокупця" => method switch { "CASH" => ("301", "361"), "CARD" => ("333", "361"), "TRANSFER" => ("311", "361"), "REFUND" => ("361", "301"), _ => ("", "") },
        _ => ("", "")
    };

    private static decimal Dec(string? s) => decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : decimal.MinValue;

    public static AccountingPackage ParseXml(string text)
    {
        var pkg = new AccountingPackage { Format = "XML" };
        XDocument doc;
        try { doc = XDocument.Parse(text); }
        catch (Exception ex) { pkg.Errors.Add("Пакет не є коректним XML: " + ex.Message); return pkg; }
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
        if (doc.Root?.Name.LocalName != "Message") { pkg.Errors.Add("Кореневий елемент має бути Message"); return pkg; }
        pkg.SourceNumber = doc.Root.Element(ns + "Header")?.Element(ns + "Number")?.Value;
        if (string.IsNullOrWhiteSpace(pkg.SourceNumber)) pkg.Errors.Add("Header/Number: не вказано номер пакета");
        var docs = doc.Root.Element(ns + "Body")?.Elements(ns + "Document").ToList() ?? new List<XElement>();
        if (docs.Count == 0) pkg.Errors.Add("Body: пакет не містить документів");
        foreach (var (e, i) in docs.Select((e, i) => (e, i + 1)))
        {
            var kind = (string?)e.Attribute("type") ?? "";
            var method = (string?)e.Attribute("method");
            var amount = Dec((string?)e.Attribute("amount"));
            var number = (string?)e.Attribute("number") ?? "";
            if (kind is not ("РеалізаціяПослуг" or "ОплатаВідПокупця")) { pkg.Errors.Add($"Документ {i}: невідомий тип «{kind}»"); continue; }
            if (string.IsNullOrWhiteSpace(number)) pkg.Errors.Add($"Документ {i}: не вказано номер");
            if (amount == decimal.MinValue) { pkg.Errors.Add($"Документ {i} ({number}): сума не є числом"); continue; }
            var (dt, kt) = Accounts(kind, method);
            if (dt == "") { pkg.Errors.Add($"Документ {i} ({number}): невідомий спосіб оплати «{method}»"); continue; }
            pkg.Documents.Add(new AccountingDoc
            {
                Kind = kind, Number = number, Amount = amount, Debit = dt, Credit = kt, Counterparty = (string?)e.Element(ns + "Counterparty")?.Attribute("code"),
                Date = DateTime.TryParse((string?)e.Attribute("date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dd) ? dd : null
            });
        }
        pkg.Amount = pkg.Documents.Where(x => x.Kind == "РеалізаціяПослуг").Sum(x => x.Amount);
        return pkg;
    }

    /// <summary>CSV-реєстр: заголовок doc_type;number;date;amount;counterparty;method (UTF-8, роздільник «;»).</summary>
    public static AccountingPackage ParseCsv(string text)
    {
        var pkg = new AccountingPackage { Format = "CSV" };
        var lines = text.TrimStart('﻿').Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2) { pkg.Errors.Add("Реєстр порожній"); return pkg; }
        var head = lines[0].Split(';').Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(string n) => head.IndexOf(n);
        if (new[] { "doc_type", "number", "amount" }.Any(n => Col(n) < 0)) { pkg.Errors.Add("Заголовок має містити doc_type;number;date;amount;counterparty;method"); return pkg; }
        foreach (var (line, i) in lines.Skip(1).Select((l, i) => (l, i + 2)))
        {
            var c = line.Split(';');
            string? V(string n) => Col(n) >= 0 && Col(n) < c.Length ? c[Col(n)].Trim() : null;
            if (V("doc_type") == "package") { pkg.SourceNumber = V("number"); continue; }
            var kind = V("doc_type") ?? ""; var method = V("method"); var amount = Dec(V("amount"));
            var (dt, kt) = Accounts(kind, method);
            if (dt == "" || amount == decimal.MinValue) { pkg.Errors.Add($"Рядок {i}: невідомий документ або сума"); continue; }
            pkg.Documents.Add(new AccountingDoc { Kind = kind, Number = V("number") ?? "", Amount = amount, Counterparty = V("counterparty"), Debit = dt, Credit = kt });
        }
        pkg.Amount = pkg.Documents.Where(x => x.Kind == "РеалізаціяПослуг").Sum(x => x.Amount);
        return pkg;
    }

    private static IResult? Denied(HttpRequest r, SandboxOptions o)
    {
        var k = r.Headers["X-Api-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(k) || (!string.IsNullOrEmpty(o.Accounting.ApiKey) && !PayModule.FixedEquals(k, o.Accounting.ApiKey)))
            return Results.Json(new { code = "UNAUTHORIZED", message = "Невірний X-Api-Key" }, statusCode: (int)HttpStatusCode.Unauthorized);
        return null;
    }
}

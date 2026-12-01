// Передача пакета фінмодуля (lab_finance_export) у бухгалтерію (BAS/1С): XML обміну (Header + Body/Document: «РеалізаціяПослуг»
// за замовленням і контрагентом, «ОплатаВідПокупця» за способом оплати) або CSV-реєстр. Відправка на Lab:Integrations:Accounting:BaseUrl,
// після прийому пакет стає SENT (ExternalRef — ідентифікатор у бухгалтерії), після проведення — CONFIRMED.
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integrations;

public sealed class AccountingExchangeService
{
    private const string Service = "Бухгалтерська система";
    public static readonly XNamespace Ns = "urn:medlink:lis:accounting-exchange:1.0";
    private readonly LisDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly ExternalIntegrationsOptions _o;
    private readonly FinanceCashService _cash;
    private readonly IAuditService _audit;

    public AccountingExchangeService(LisDbContext db, IHttpClientFactory http, ExternalIntegrationsOptions o, FinanceCashService cash, IAuditService audit)
    { _db = db; _http = http; _o = o; _cash = cash; _audit = audit; }

    public bool IsConfigured => _o.Accounting.IsConfigured;
    private bool Csv => string.Equals(_o.Accounting.Format, "CSV", StringComparison.OrdinalIgnoreCase);

    private static JsonNode? Get(JsonNode? n, string name) =>
        n is JsonObject o ? (o[name] ?? o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value) : null;
    private static string? S(JsonNode? n, string name) => ExternalHttp.Str(Get(n, name));
    private static decimal D(JsonNode? n, string name) => ExternalHttp.Dec(Get(n, name));
    private static string Money(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string Date(string? iso) => DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var d) ? d.ToString("yyyy-MM-ddTHH:mm:ss") : "";

    private sealed record Doc(string Type, string Number, string Date, decimal Amount, string Counterparty, string? CounterpartyKind, string? Method, string? Fiscal, List<XElement> Lines);

    private static List<Doc> Documents(JsonNode payload)
    {
        var docs = new List<Doc>();
        foreach (var g in (Get(payload, "charges") as JsonArray ?? new JsonArray()).GroupBy(c => S(c, "orderNumber") ?? ""))
        {
            var date = Date(g.Select(c => S(c, "releasedAt")).FirstOrDefault(x => x != null));
            foreach (var part in new[] { "payer", "patient" })
            {
                var rows = g.Select(c => (c, amount: part == "payer" ? D(c, "PayerAmount") : D(c, "PatientAmount"))).Where(x => x.amount != 0).ToList();
                if (rows.Count == 0) continue;
                var counterparty = part == "payer" ? S(rows[0].c, "payerCode") ?? "PAYER" : "PATIENT";
                var lines = rows.Select(x => new XElement(Ns + "Line", new XAttribute("code", S(x.c, "Code") ?? ""), new XAttribute("name", S(x.c, "Name") ?? ""), new XAttribute("amount", Money(x.amount)))).ToList();
                docs.Add(new Doc("РеалізаціяПослуг", part == "payer" ? $"{g.Key}/{counterparty}" : g.Key, date, rows.Sum(x => x.amount), counterparty, part == "payer" ? S(rows[0].c, "PayerKind") : "PATIENT", null, null, lines));
            }
        }
        foreach (var p in Get(payload, "payments") as JsonArray ?? new JsonArray())
        {
            var amount = D(p, "Amount");
            docs.Add(new Doc("ОплатаВідПокупця", S(p, "ReceiptNumber") ?? "", Date(S(p, "PaidAt")), Math.Abs(amount), "PATIENT", "PATIENT", amount < 0 ? "REFUND" : S(p, "Method") ?? "CASH", S(p, "fiscalNumber"),
                new List<XElement> { new(Ns + "Basis", new XAttribute("orderNumber", S(p, "orderNumber") ?? ""), new XAttribute("register", S(p, "registerCode") ?? ""), new XAttribute("shift", S(p, "shiftNumber") ?? "")) }));
        }
        return docs;
    }

    /// <summary>Файл пакета у форматі бухгалтерії (XML обміну або CSV-реєстр).</summary>
    public async Task<(byte[] Content, string ContentType, string FileName)> FileAsync(string exportId, string? format = null)
    {
        var e = await LoadAsync(exportId);
        var csv = format == null ? Csv : string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var text = csv ? BuildCsv(e) : BuildXml(e, _o.Accounting.OrganizationEdrpou);
        return (new UTF8Encoding(false).GetBytes(text), csv ? "text/csv; charset=utf-8" : "application/xml; charset=utf-8", $"{e.Number}.{(csv ? "csv" : "xml")}");
    }

    public static string BuildXml(LabFinanceExport e, string? edrpou)
    {
        var payload = JsonNode.Parse(e.PayloadJson) ?? new JsonObject();
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "Message",
                new XElement(Ns + "Header",
                    new XElement(Ns + "ExchangePlan", "MedLinkLIS"), new XElement(Ns + "Number", e.Number), new XElement(Ns + "Created", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss")),
                    new XElement(Ns + "PeriodFrom", e.PeriodFrom.ToString("yyyy-MM-dd")), new XElement(Ns + "PeriodTo", e.PeriodTo.ToString("yyyy-MM-dd")),
                    new XElement(Ns + "Organization", new XAttribute("edrpou", edrpou ?? ""))),
                new XElement(Ns + "Body", Documents(payload).Select(d => new XElement(Ns + "Document",
                    new XAttribute("type", d.Type), new XAttribute("number", d.Number), new XAttribute("date", d.Date), new XAttribute("amount", Money(d.Amount)),
                    d.Method == null ? null : new XAttribute("method", d.Method), d.Fiscal == null ? null : new XAttribute("fiscalNumber", d.Fiscal),
                    new XElement(Ns + "Counterparty", new XAttribute("code", d.Counterparty), new XAttribute("kind", d.CounterpartyKind ?? "")), d.Lines)))));
        return doc.Declaration + "\n" + doc.Root;
    }

    public static string BuildCsv(LabFinanceExport e)
    {
        var payload = JsonNode.Parse(e.PayloadJson) ?? new JsonObject();
        var sb = new StringBuilder("doc_type;number;date;amount;counterparty;method\n");
        sb.Append($"package;{e.Number};{e.PeriodFrom:yyyy-MM-dd};;;\n");
        foreach (var d in Documents(payload)) sb.Append($"{d.Type};{d.Number.Replace(";", ",")};{d.Date};{Money(d.Amount)};{d.Counterparty};{d.Method}\n");
        return sb.ToString();
    }

    private async Task<LabFinanceExport> LoadAsync(string id) =>
        await _db.FinanceExports.FirstOrDefaultAsync(e => (e.Id == id || e.Number == id) && e.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Пакет передачі", id);

    private Task<LabIntegrationExchange?> LastAsync(string exportId) =>
        _db.IntegrationExchanges.Where(x => x.Operation == ExchangeOperations.AccountingPackage && x.EntityId == exportId).OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync();

    private Task<ExternalResponse> CallAsync(HttpMethod m, string path, HttpContent? content, CancellationToken ct)
    {
        if (!IsConfigured) throw ExternalHttp.NotConfigured("Обмін з бухгалтерією");
        return ExternalHttp.SendAsync(_http, Service, m, ExternalHttp.Url(_o.Accounting.BaseUrl!, path), h => h.TryAddWithoutValidation("X-Api-Key", _o.Accounting.ApiKey), null, _o.TimeoutSeconds, ct, content);
    }

    public async Task<object> SendAsync(string exportId, CancellationToken ct = default)
    {
        if (!IsConfigured) throw ExternalHttp.NotConfigured("Обмін з бухгалтерією");
        var e = await LoadAsync(exportId);
        if (e.Status != FinanceExportStatuses.Ready) throw new ConflictException("Надіслати можна лише пакет у стані READY");
        var (bytes, contentType, _) = await FileAsync(e.Id);
        var row = new LabIntegrationExchange { System = ExchangeSystems.Accounting, Operation = ExchangeOperations.AccountingPackage, EntityType = "lab_finance_export", EntityId = e.Id, Amount = e.ChargesAmount, RequestJson = JsonSerializer.Serialize(new { e.Number, format = Csv ? "CSV" : "XML", bytes = bytes.Length }) };
        _db.IntegrationExchanges.Add(row);
        ExternalResponse r;
        try
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
            r = await CallAsync(HttpMethod.Post, "api/v1/packages", content, ct);
        }
        catch (ExternalServiceException ex)
        {
            row.Status = ExchangeStatuses.Failed; row.ResultText = ex.Message; row.CompletedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(CancellationToken.None);
            throw new LisException(502, "Помилка зовнішнього сервісу", ex.Message) { Code = "ACCOUNTING_UNAVAILABLE" };
        }
        row.ResponseJson = r.Text; row.ExternalId = ExternalHttp.Str(r.Json?["packageId"]); row.ResultCode = ExternalHttp.Str(r.Json?["status"]);
        if (r.Status is < 200 or >= 300 || row.ResultCode == "REJECTED")
        {
            row.Status = ExchangeStatuses.Failed; row.CompletedAt = DateTime.UtcNow;
            row.ResultText = r.Json?["errors"] is JsonArray errs && errs.Count > 0 ? "Бухгалтерія не прийняла пакет: " + string.Join("; ", errs.Take(5).Select(x => x?.ToString())) : ExternalHttp.Fail(Service, r).Message;
            await _db.SaveChangesAsync(CancellationToken.None);
            throw new LisException(422, "Пакет не прийнято", row.ResultText) { Code = "ACCOUNTING_REJECTED" };
        }
        row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        await _db.SaveChangesAsync(CancellationToken.None);
        await _cash.ExportMarkSentAsync(e.Id, new ExportSentRequest { ExternalRef = row.ExternalId });
        if (row.ResultCode == "POSTED") return await SyncAsync(e.Id, ct);
        return new { export = await ExportAsync(e.Id), exchange = InsuranceExchangeService.ExchangeDto(row) };
    }

    private async Task<object?> ExportAsync(string id) => (await _cash.ExportsAsync(null)).FirstOrDefault(x => (string?)x.GetType().GetProperty("Id")?.GetValue(x) == id);

    public async Task<object> SyncAsync(string exportId, CancellationToken ct = default)
    {
        var e = await LoadAsync(exportId);
        var row = await LastAsync(e.Id) ?? throw new ConflictException("Пакет у бухгалтерію ще не надсилався");
        if (row.Status == ExchangeStatuses.Pending && row.ExternalId != null) await ApplyAsync(row, e, ct);
        return new { export = await ExportAsync(e.Id), exchange = InsuranceExchangeService.ExchangeDto(row) };
    }

    private async Task ApplyAsync(LabIntegrationExchange row, LabFinanceExport e, CancellationToken ct)
    {
        row.Attempts++;
        try
        {
            var r = await CallAsync(HttpMethod.Get, $"api/v1/packages/{Uri.EscapeDataString(row.ExternalId!)}", null, ct);
            if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
            row.ResultCode = ExternalHttp.Str(r.Json?["status"]); row.ResponseJson = r.Text;
            if (row.ResultCode == "POSTED")
            {
                row.Status = ExchangeStatuses.Done; row.ExternalRef = ExternalHttp.Str(r.Json?["journalNumber"]); row.CompletedAt = DateTime.UtcNow; row.NextCheckAt = null;
                await _db.SaveChangesAsync(CancellationToken.None);
                if (e.Status == FinanceExportStatuses.Sent) await _cash.ExportConfirmAsync(e.Id);
                return;
            }
            if (row.ResultCode == "REJECTED")
            {
                row.Status = ExchangeStatuses.Failed; row.CompletedAt = DateTime.UtcNow; row.NextCheckAt = null;
                row.ResultText = "Бухгалтерія не провела пакет: " + string.Join("; ", (r.Json?["errors"] as JsonArray ?? new JsonArray()).Take(5).Select(x => x?.ToString()));
            }
            else row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        }
        catch (ExternalServiceException ex) { row.ResultText = ex.Message; row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds) * Math.Min(10, row.Attempts)); }
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    public async Task<int> SyncDueAsync(DateTime now, CancellationToken ct)
    {
        if (!IsConfigured) return 0;
        var due = await _db.IntegrationExchanges.Where(x => x.System == ExchangeSystems.Accounting && x.Status == ExchangeStatuses.Pending && x.ExternalId != null && (x.NextCheckAt == null || x.NextCheckAt <= now))
            .OrderBy(x => x.NextCheckAt).Take(50).ToListAsync(ct);
        foreach (var row in due)
            if (await _db.FinanceExports.FirstOrDefaultAsync(e => e.Id == row.EntityId, ct) is { } e) await ApplyAsync(row, e, ct);
        return due.Count;
    }
}

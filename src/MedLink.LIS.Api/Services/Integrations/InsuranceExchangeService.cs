// Обмін зі страховими (ІНГО та інші) за загальним API страхових (/v1): перевірка поліса, гарантійний лист на послуги
// (запит → рішення страхової → погодження lab_preauth), реєстр наданих послуг за рахунком і акт страхової.
// Адреса й токен страхової — Lab:Integrations:Insurance:Insurers:{код платника}. Кожна операція — у журналі lab_integration_exchange.
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integrations;

public sealed class InsuranceExchangeService
{
    private const string Service = "Сервіс страхової";
    private readonly LisDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly ExternalIntegrationsOptions _o;
    private readonly FinancePreauthService _preauth;
    private readonly IAuditService _audit;

    public InsuranceExchangeService(LisDbContext db, IHttpClientFactory http, ExternalIntegrationsOptions o, FinancePreauthService preauth, IAuditService audit)
    { _db = db; _http = http; _o = o; _preauth = preauth; _audit = audit; }

    public static string PolicyStatusLabel(string? s) => s switch
    {
        "VALID" => "Чинний", "EXPIRED" => "Не діє на дату", "BLOCKED" => "Заблоковано", "NOT_FOUND" => "Не знайдено у страховій", _ => s ?? "—"
    };

    private InsurerEndpoint Endpoint(LabPayer payer) =>
        payer.Kind != PayerKinds.Insurance ? throw new ConflictException("Платник не є страховою програмою")
            : _o.Insurance.For(payer.Code) ?? throw ExternalHttp.NotConfigured($"Обмін зі страховою «{payer.Name}»");

    private async Task<ExternalResponse> CallAsync(InsurerEndpoint e, HttpMethod m, string path, object? body, CancellationToken ct)
    {
        var r = await ExternalHttp.SendAsync(_http, Service, m, ExternalHttp.Url(e.BaseUrl!, path), h => h.TryAddWithoutValidation("Client-Token", e.ClientToken), body, _o.TimeoutSeconds, ct);
        if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
        return r;
    }

    public bool IsConfiguredFor(string? payerCode) => _o.Insurance.For(payerCode) != null;

    // ------------------------------------------------------------------ поліс

    public async Task<object> CheckPolicyAsync(string insuranceId, CancellationToken ct = default)
    {
        var ins = await _db.PatientInsurances.Include(i => i.Payer).Include(i => i.PatientCard).FirstOrDefaultAsync(i => i.Id == insuranceId && i.RecordState != RecordStates.Deleted, ct)
                  ?? throw NotFoundException.For("Поліс пацієнта", insuranceId);
        var e = Endpoint(ins.Payer!);
        var row = new LabIntegrationExchange { System = ExchangeSystems.Insurance, Operation = ExchangeOperations.PolicyCheck, EntityType = "ord_patient_insurance", EntityId = ins.Id, ExternalRef = ins.PolicyNumber };
        _db.IntegrationExchanges.Add(row);
        try
        {
            var r = await CallAsync(e, HttpMethod.Post, "v1/policies/check", new { policyNumber = ins.PolicyNumber, onDate = DateTime.UtcNow.ToString("yyyy-MM-dd"), birthDate = ins.PatientCard?.Birthday?.ToString("yyyy-MM-dd"), lastName = ins.PatientCard?.LastName }, ct);
            row.Status = ExchangeStatuses.Done; row.ResultCode = ExternalHttp.Str(r.Json?["status"]); row.ResponseJson = r.Text; row.Amount = ExternalHttp.Dec(r.Json?["franchiseAmount"]);
            row.ResultText = PolicyStatusLabel(row.ResultCode);
        }
        catch (ExternalServiceException ex) { row.Status = ExchangeStatuses.Failed; row.ResultCode = "UNAVAILABLE"; row.ResultText = ex.Message; }
        row.CompletedAt = DateTime.UtcNow;
        _audit.Log("INSURANCE_POLICY_CHECK", "ord_patient_insurance", ins.Id, null, new { ins.PolicyNumber, row.ResultCode });
        await _db.SaveChangesAsync(CancellationToken.None);
        return PolicyCheckDto(row);
    }

    public static object PolicyCheckDto(LabIntegrationExchange row)
    {
        JsonNode? j = null;
        try { j = row.ResponseJson == null ? null : JsonNode.Parse(row.ResponseJson); } catch (JsonException) { }
        return new
        {
            insuranceId = row.EntityId, status = row.ResultCode, statusLabel = row.Status == ExchangeStatuses.Failed ? "Страхова недоступна" : PolicyStatusLabel(row.ResultCode),
            programName = ExternalHttp.Str(j?["programName"]), validFrom = ExternalHttp.Str(j?["validFrom"]), validTo = ExternalHttp.Str(j?["validTo"]),
            franchiseAmount = row.Amount, checkedAt = row.CompletedAt ?? row.CreatedOn, error = row.Status == ExchangeStatuses.Failed ? row.ResultText : null
        };
    }

    public async Task<List<object>> PolicyChecksAsync(string patientId)
    {
        var ids = await _db.PatientInsurances.AsNoTracking().Where(i => i.PatientCardId == patientId).Select(i => i.Id).ToListAsync();
        var rows = await _db.IntegrationExchanges.AsNoTracking().Where(x => x.Operation == ExchangeOperations.PolicyCheck && x.EntityId != null && ids.Contains(x.EntityId)).ToListAsync();
        return rows.GroupBy(x => x.EntityId).Select(g => PolicyCheckDto(g.OrderByDescending(x => x.CreatedOn).First())).ToList();
    }

    // ------------------------------------------------------------------ гарантійний лист

    private Task<LabIntegrationExchange?> LastAsync(string op, string entityType, string entityId) =>
        _db.IntegrationExchanges.Where(x => x.Operation == op && x.EntityType == entityType && x.EntityId == entityId).OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync();

    public static object? ExchangeDto(LabIntegrationExchange? x) => x == null ? null : new
    {
        x.Id, x.Operation, x.Status, x.ExternalId, x.ExternalRef, x.ResultCode, x.ResultText, x.Amount, sentAt = x.CreatedOn, x.CompletedAt
    };

    public async Task<object> SendGuaranteeAsync(string preauthId, CancellationToken ct = default)
    {
        var p = await _db.Preauths.Include(x => x.Payer).Include(x => x.PatientInsurance).Include(x => x.Patient).FirstOrDefaultAsync(x => (x.Id == preauthId || x.Number == preauthId) && x.RecordState != RecordStates.Deleted, ct)
                ?? throw NotFoundException.For("Погодження страхової", preauthId);
        var e = Endpoint(p.Payer!);
        if (p.Status != PreauthStatuses.Requested) throw new ConflictException("Надіслати можна лише запит, що очікує рішення");
        if (await LastAsync(ExchangeOperations.Guarantee, "lab_preauth", p.Id) is { Status: not ExchangeStatuses.Failed } sent)
            return new { preauth = await _preauth.GetAsync(p.Id), exchange = ExchangeDto(sent) };
        var policy = p.PatientInsurance?.PolicyNumber
                     ?? (await _db.PatientInsurances.AsNoTracking().Where(i => i.PatientCardId == p.PatientId && i.PayerId == p.PayerId && i.IsActive && i.RecordState != RecordStates.Deleted).ToListAsync(ct))
                         .Where(i => i.IsValidAt(DateTime.UtcNow)).OrderByDescending(i => i.ValidTo ?? DateTime.MaxValue).Select(i => i.PolicyNumber).FirstOrDefault()
                     ?? throw ValidationException.Field("patientInsuranceId", "У пацієнта немає чинного поліса цієї страхової програми");
        var items = await _db.PreauthItems.AsNoTracking().Where(i => i.PreauthId == p.Id).OrderBy(i => i.Code).ToListAsync(ct);
        var body = new
        {
            externalRef = p.Number, policyNumber = policy,
            patient = new { name = p.Patient?.Caption, birthDate = p.Patient?.Birthday?.ToString("yyyy-MM-dd") },
            services = items.Select(i => new { code = i.Code, name = i.Name, amount = i.Amount })
        };
        var row = new LabIntegrationExchange { System = ExchangeSystems.Insurance, Operation = ExchangeOperations.Guarantee, EntityType = "lab_preauth", EntityId = p.Id, Amount = p.RequestedAmount, RequestJson = JsonSerializer.Serialize(body, ExternalHttp.Json) };
        _db.IntegrationExchanges.Add(row);
        try
        {
            var r = await CallAsync(e, HttpMethod.Post, "v1/guarantees", body, ct);
            row.ExternalId = ExternalHttp.Str(r.Json?["guaranteeId"]);
            row.ResultCode = ExternalHttp.Str(r.Json?["status"]); row.ResponseJson = r.Text;
            row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        }
        catch (ExternalServiceException ex) { row.Status = ExchangeStatuses.Failed; row.ResultText = ex.Message; row.CompletedAt = DateTime.UtcNow; }
        _audit.Log("INSURANCE_GUARANTEE_SEND", "lab_preauth", p.Id, null, new { p.Number, row.ExternalId, row.Status });
        await _db.SaveChangesAsync(CancellationToken.None);
        if (row.Status == ExchangeStatuses.Pending && row.ResultCode is "APPROVED" or "REJECTED") return await SyncGuaranteeAsync(p.Id, ct);
        if (row.Status == ExchangeStatuses.Failed) throw new LisException(502, "Помилка зовнішнього сервісу", row.ResultText ?? Service) { Code = "INSURER_UNAVAILABLE" };
        return new { preauth = await _preauth.GetAsync(p.Id), exchange = ExchangeDto(row) };
    }

    /// <summary>Дочитати рішення страхової і перенести в погодження (лист, строк, погоджені послуги або відмова з причиною).</summary>
    public async Task<object> SyncGuaranteeAsync(string preauthId, CancellationToken ct = default)
    {
        var p = await _db.Preauths.Include(x => x.Payer).FirstOrDefaultAsync(x => (x.Id == preauthId || x.Number == preauthId) && x.RecordState != RecordStates.Deleted, ct)
                ?? throw NotFoundException.For("Погодження страхової", preauthId);
        var row = await LastAsync(ExchangeOperations.Guarantee, "lab_preauth", p.Id) ?? throw new ConflictException("Запит у страхову ще не надсилався");
        if (row.Status == ExchangeStatuses.Pending && row.ExternalId != null) await ApplyGuaranteeAsync(row, p, Endpoint(p.Payer!), ct);
        return new { preauth = await _preauth.GetAsync(p.Id), exchange = ExchangeDto(row) };
    }

    private async Task ApplyGuaranteeAsync(LabIntegrationExchange row, LabPreauth p, InsurerEndpoint e, CancellationToken ct)
    {
        row.Attempts++;
        ExternalResponse r;
        try { r = await CallAsync(e, HttpMethod.Get, $"v1/guarantees/{Uri.EscapeDataString(row.ExternalId!)}", null, ct); }
        catch (ExternalServiceException ex)
        {
            row.ResultText = ex.Message; row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds) * Math.Min(10, row.Attempts));
            await _db.SaveChangesAsync(CancellationToken.None);
            return;
        }
        var status = ExternalHttp.Str(r.Json?["status"]);
        row.ResultCode = status; row.ResponseJson = r.Text;
        if (status == "APPROVED")
        {
            if (p.Status == PreauthStatuses.Requested)
            {
                var approved = (r.Json?["services"] as JsonArray ?? new JsonArray()).Where(s => s?["approved"]?.GetValue<bool?>() == true).Select(s => ExternalHttp.Str(s?["code"])!).Where(c => c != null).ToList();
                var franchise = ExternalHttp.Dec(r.Json?["franchiseAmount"]);
                await _preauth.ApproveAsync(p.Id, new PreauthApproveRequest
                {
                    AuthorizationNumber = ExternalHttp.Str(r.Json?["authorizationNumber"]),
                    ValidTo = DateTime.TryParse(ExternalHttp.Str(r.Json?["validTo"]), out var vt) ? DateTime.SpecifyKind(vt, DateTimeKind.Utc) : null,
                    ApprovedTestIds = approved, Note = franchise > 0 ? $"Франшиза за рішенням страхової: {franchise:0.00} грн" : null
                });
            }
            row.Status = ExchangeStatuses.Done; row.ExternalRef = ExternalHttp.Str(r.Json?["authorizationNumber"]); row.Amount = ExternalHttp.Dec(r.Json?["approvedAmount"]);
            row.ResultText = null; row.CompletedAt = DateTime.UtcNow; row.NextCheckAt = null;
        }
        else if (status == "REJECTED")
        {
            var reason = ExternalHttp.Str(r.Json?["reasonText"]) ?? "Відмовлено страховою";
            if (p.Status == PreauthStatuses.Requested) await _preauth.RejectAsync(p.Id, reason);
            row.Status = ExchangeStatuses.Done; row.ResultText = reason; row.CompletedAt = DateTime.UtcNow; row.NextCheckAt = null;
        }
        else row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    // ------------------------------------------------------------------ реєстр і акт

    public async Task<object> SendRegistryAsync(string invoiceId, CancellationToken ct = default)
    {
        var inv = await _db.Invoices.Include(i => i.Payer).FirstOrDefaultAsync(i => (i.Id == invoiceId || i.Number == invoiceId) && i.RecordState != RecordStates.Deleted, ct)
                  ?? throw NotFoundException.For("Рахунок", invoiceId);
        var e = Endpoint(inv.Payer!);
        if (inv.Status == "CANCELLED") throw new ConflictException("Рахунок анульовано");
        if (await LastAsync(ExchangeOperations.Registry, "lab_invoice", inv.Id) is { Status: not ExchangeStatuses.Failed } sent) return new { invoiceId = inv.Id, exchange = ExchangeDto(sent) };
        var chargeIds = JsonSerializer.Deserialize<List<string>>(inv.ChargeIdsJson) ?? new();
        if (inv.OrderId != null && chargeIds.Count == 0) chargeIds = await _db.OrderCharges.Where(c => c.OrderId == inv.OrderId && c.PayerId == inv.PayerId).Select(c => c.Id).ToListAsync(ct);
        var charges = await _db.OrderCharges.AsNoTracking().Include(c => c.Order).Where(c => chargeIds.Contains(c.Id)).ToListAsync(ct);
        if (charges.Count == 0) throw new ConflictException("Рахунок не містить послуг");
        var body = new
        {
            number = inv.Number, payerCode = inv.Payer!.Code, periodFrom = inv.PeriodFrom?.ToString("yyyy-MM-dd"), periodTo = inv.PeriodTo?.ToString("yyyy-MM-dd"), clinicEdrpou = (string?)null,
            lines = charges.OrderBy(c => c.Order!.OrderNumber).ThenBy(c => c.Code).Select(c => new
            {
                lineId = c.Id, orderNumber = c.Order!.OrderNumber, policyNumber = c.Order.InsurancePolicyNumber, authorizationNumber = c.Order.AuthorizationNumber,
                serviceCode = c.Code, serviceName = c.Name, performedAt = (c.Order.ReleasedAt ?? c.Order.CreatedOn).ToString("yyyy-MM-dd"), amount = c.PayerAmount
            })
        };
        var row = new LabIntegrationExchange { System = ExchangeSystems.Insurance, Operation = ExchangeOperations.Registry, EntityType = "lab_invoice", EntityId = inv.Id, Amount = charges.Sum(c => c.PayerAmount), RequestJson = JsonSerializer.Serialize(body, ExternalHttp.Json) };
        _db.IntegrationExchanges.Add(row);
        try
        {
            var r = await CallAsync(e, HttpMethod.Post, "v1/registries", body, ct);
            row.ExternalId = ExternalHttp.Str(r.Json?["registryId"]); row.ResultCode = ExternalHttp.Str(r.Json?["status"]); row.ResponseJson = r.Text;
            row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        }
        catch (ExternalServiceException ex) { row.Status = ExchangeStatuses.Failed; row.ResultText = ex.Message; row.CompletedAt = DateTime.UtcNow; }
        _audit.Log("INSURANCE_REGISTRY_SEND", "lab_invoice", inv.Id, null, new { inv.Number, row.ExternalId, row.Status });
        await _db.SaveChangesAsync(CancellationToken.None);
        if (row.Status == ExchangeStatuses.Failed) throw new LisException(502, "Помилка зовнішнього сервісу", row.ResultText ?? Service) { Code = "INSURER_UNAVAILABLE" };
        return new { invoiceId = inv.Id, exchange = ExchangeDto(row) };
    }

    public async Task<object> SyncRegistryAsync(string invoiceId, CancellationToken ct = default)
    {
        var inv = await _db.Invoices.Include(i => i.Payer).FirstOrDefaultAsync(i => i.Id == invoiceId || i.Number == invoiceId, ct) ?? throw NotFoundException.For("Рахунок", invoiceId);
        var row = await LastAsync(ExchangeOperations.Registry, "lab_invoice", inv.Id) ?? throw new ConflictException("Реєстр у страхову ще не надсилався");
        if (row.Status == ExchangeStatuses.Pending && row.ExternalId != null) await ApplyRegistryAsync(row, Endpoint(inv.Payer!), ct);
        return new { invoiceId = inv.Id, exchange = ExchangeDto(row) };
    }

    private async Task ApplyRegistryAsync(LabIntegrationExchange row, InsurerEndpoint e, CancellationToken ct)
    {
        row.Attempts++;
        try
        {
            var r = await CallAsync(e, HttpMethod.Get, $"v1/registries/{Uri.EscapeDataString(row.ExternalId!)}", null, ct);
            row.ResultCode = ExternalHttp.Str(r.Json?["status"]);
            if (ExternalHttp.Str(r.Json?["actNumber"]) != null)
            {
                var act = await CallAsync(e, HttpMethod.Get, $"v1/registries/{Uri.EscapeDataString(row.ExternalId!)}/act", null, ct);
                var disputed = act.Json?["disputedLines"] as JsonArray ?? new JsonArray();
                row.Status = ExchangeStatuses.Done; row.ExternalRef = ExternalHttp.Str(act.Json?["actNumber"]); row.Amount = ExternalHttp.Dec(act.Json?["acceptedAmount"]);
                row.ResponseJson = act.Text; row.CompletedAt = DateTime.UtcNow; row.NextCheckAt = null;
                row.ResultText = disputed.Count == 0 ? null : $"Не прийнято послуг: {disputed.Count} (" + string.Join("; ", disputed.Take(5).Select(d => $"{ExternalHttp.Str(d?["serviceCode"])}: {ExternalHttp.Str(d?["reasonText"])}")) + ")";
            }
            else row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds));
        }
        catch (ExternalServiceException ex) { row.ResultText = ex.Message; row.NextCheckAt = DateTime.UtcNow.AddSeconds(Math.Max(5, _o.PollIntervalSeconds) * Math.Min(10, row.Attempts)); }
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>Фоновий прохід: дочитати рішення і акти, що очікують.</summary>
    public async Task<int> SyncDueAsync(DateTime now, CancellationToken ct)
    {
        var due = await _db.IntegrationExchanges.Where(x => x.System == ExchangeSystems.Insurance && x.Status == ExchangeStatuses.Pending && x.ExternalId != null && (x.NextCheckAt == null || x.NextCheckAt <= now))
            .OrderBy(x => x.NextCheckAt).Take(50).ToListAsync(ct);
        foreach (var row in due)
        {
            if (row.Operation == ExchangeOperations.Guarantee)
            {
                var p = await _db.Preauths.Include(x => x.Payer).FirstOrDefaultAsync(x => x.Id == row.EntityId, ct);
                if (p?.Payer == null || _o.Insurance.For(p.Payer.Code) is not { } e) continue;
                await ApplyGuaranteeAsync(row, p, e, ct);
            }
            else if (row.Operation == ExchangeOperations.Registry)
            {
                var inv = await _db.Invoices.Include(i => i.Payer).FirstOrDefaultAsync(i => i.Id == row.EntityId, ct);
                if (inv?.Payer == null || _o.Insurance.For(inv.Payer.Code) is not { } e) continue;
                await ApplyRegistryAsync(row, e, ct);
            }
        }
        return due.Count;
    }
}

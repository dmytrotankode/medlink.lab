using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class IssuePartnerKeyRequest
{
    public string? Kind { get; set; }
    public string? SubjectId { get; set; }
    public string? IssuedTo { get; set; }
    public int? Days { get; set; }
}

public sealed class PartnerOrderRequest
{
    public string? LastName { get; set; }
    public string? FirstName { get; set; }
    public string? MiddleName { get; set; }
    public DateTime? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string? Phone { get; set; }
    public string? ClinicNumber { get; set; }
    public string? DoctorName { get; set; }
    public List<string> Codes { get; set; } = new();
    public bool IsCito { get; set; }
    public string? ClinicalNotes { get; set; }
}

public sealed class PartnerPortalService
{
    public const string Header = "X-MedLink-Partner-Key";
    public const int DefaultDays = 365;

    private static readonly JsonSerializerOptions NodeOptions = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private readonly IClinicSettings _clinic;
    private readonly OrderService _orders;
    private readonly ClientService _clients;
    private readonly ReportService _reports;
    private readonly SampleService _samples;
    private readonly BillingService _billing;

    public PartnerPortalService(LisDbContext db, ICurrentEmployee current, IAuditService audit, IClinicSettings clinic,
        OrderService orders, ClientService clients, ReportService reports, SampleService samples, BillingService billing)
    { _db = db; _current = current; _audit = audit; _clinic = clinic; _orders = orders; _clients = clients; _reports = reports; _samples = samples; _billing = billing; }

    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim()))).ToLowerInvariant();

    private static string ModuleOf(string kind) => kind == PartnerKinds.Doctor ? LabModules.DoctorPortal : LabModules.ClinicPortal;

    private async Task EnsureModuleAsync(string kind)
    {
        var module = ModuleOf(kind);
        if (!await _clinic.ModuleEnabledAsync(module)) throw LabModules.DisabledError(module);
    }

    public static LisException KeyRequired() =>
        new(401, "Потрібен ключ доступу", "Введіть ключ доступу до порталу, який видала лабораторія.") { Code = "PARTNER_KEY_REQUIRED" };

    public static LisException KeyInvalid() =>
        new(403, "Ключ недійсний", "Ключ доступу недійсний, відкликаний або його строк дії минув. Зверніться до лабораторії за новим ключем.") { Code = "PARTNER_KEY_INVALID" };

    public async Task<object> IssueKeyAsync(IssuePartnerKeyRequest req)
    {
        var kind = (req.Kind ?? "").Trim().ToUpperInvariant();
        if (kind is not (PartnerKinds.Doctor or PartnerKinds.Clinic)) throw ValidationException.Field("kind", "Тип порталу: DOCTOR (лікар-замовник) або CLINIC (клініка-клієнт)");
        await EnsureModuleAsync(kind);
        if (string.IsNullOrWhiteSpace(req.SubjectId)) throw ValidationException.Field("subjectId", kind == PartnerKinds.Doctor ? "Оберіть лікаря" : "Оберіть клініку-клієнта");
        var days = req.Days ?? DefaultDays;
        if (days is < 1 or > 730) throw ValidationException.Field("days", "Строк дії ключа: від 1 до 730 діб");
        string subjectId, subjectName;
        if (kind == PartnerKinds.Doctor)
        {
            var e = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.SubjectId) ?? throw NotFoundException.For("Лікар", req.SubjectId);
            subjectId = e.Id; subjectName = e.Caption ?? e.Id;
        }
        else
        {
            var key0 = req.SubjectId.Trim();
            var p = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(x => (x.Id == key0 || x.Code == key0) && x.Kind == PayerKinds.Clinic && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Клієнт (клініка)", key0);
            subjectId = p.Id; subjectName = p.Name;
        }
        var key = "mlp_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var a = new LabPartnerAccess
        {
            Kind = kind, SubjectId = subjectId, SubjectName = subjectName, IssuedTo = string.IsNullOrWhiteSpace(req.IssuedTo) ? null : req.IssuedTo.Trim(),
            KeyHash = Hash(key), KeyHint = key[^4..], ExpiresAt = DateTime.UtcNow.Date.AddDays(days + 1), IssuedById = _current.EmployeeId
        };
        _db.PartnerAccesses.Add(a);
        _audit.Log("ISSUE_KEY", "lab_partner_access", a.Id, null, new { a.Kind, a.SubjectId, a.SubjectName, a.IssuedTo, a.ExpiresAt, a.KeyHint });
        await _db.SaveChangesAsync();
        return new { a.Id, a.Kind, a.SubjectId, a.SubjectName, a.IssuedTo, a.ExpiresAt, a.KeyHint, key, portalPath = "/partner" };
    }

    public async Task<List<object>> KeysAsync(string? kind)
    {
        var q = _db.PartnerAccesses.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(a => a.Kind == k); }
        else q = q.Where(a => a.Kind != PartnerKinds.PatientApp && a.Kind != PartnerKinds.Fhir);   // ключі застосунку пацієнта й FHIR — окремі розділи
        var now = DateTime.UtcNow;
        return (await q.OrderByDescending(a => a.CreatedOn).ToListAsync()).Select(a => (object)new
        {
            a.Id, a.Kind, kindLabel = PartnerKinds.Label(a.Kind), a.SubjectId, a.SubjectName, a.IssuedTo, a.KeyHint, a.CreatedOn, a.ExpiresAt, a.RevokedAt, a.LastUsedAt,
            state = a.RevokedAt != null ? "REVOKED" : a.ExpiresAt <= now ? "EXPIRED" : "ACTIVE"
        }).ToList();
    }

    public async Task<object> RevokeKeyAsync(string id)
    {
        var a = await _db.PartnerAccesses.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Ключ доступу", id);
        if (a.RevokedAt == null)
        {
            a.RevokedAt = DateTime.UtcNow; a.RevokedById = _current.EmployeeId; a.ModifiedOn = DateTime.UtcNow;
            _audit.Log("REVOKE_KEY", "lab_partner_access", a.Id, null, new { a.Kind, a.SubjectName, a.KeyHint });
            await _db.SaveChangesAsync();
        }
        return new { a.Id, a.RevokedAt };
    }

    public async Task<LabPartnerAccess> AuthenticateAsync(string key)
    {
        var hash = Hash(key);
        var a = await _db.PartnerAccesses.FirstOrDefaultAsync(x => x.KeyHash == hash && x.RecordState != RecordStates.Deleted);
        var now = DateTime.UtcNow;
        if (a == null || a.RevokedAt != null || a.ExpiresAt <= now || a.Kind is PartnerKinds.PatientApp or PartnerKinds.Fhir) throw KeyInvalid();
        await EnsureModuleAsync(a.Kind);
        if (a.LastUsedAt == null || (now - a.LastUsedAt.Value).TotalMinutes >= 1)
        {
            a.LastUsedAt = now;
            await _db.SaveChangesAsync();
        }
        return a;
    }

    private IQueryable<LabOrder> OrdersOf(LabPartnerAccess a) =>
        a.Kind == PartnerKinds.Doctor
            ? _db.Orders.Where(o => o.DoctorId == a.SubjectId && o.RecordState != RecordStates.Deleted)
            : _db.Orders.Where(o => o.PayerId == a.SubjectId && o.RecordState != RecordStates.Deleted);

    private async Task<LabOrder> OrderOfAsync(LabPartnerAccess a, string id) =>
        await OrdersOf(a).AsNoTracking().FirstOrDefaultAsync(o => o.Id == id) ?? throw NotFoundException.For("Замовлення", id);

    private static void RequireClinic(LabPartnerAccess a, string action)
    {
        if (a.Kind != PartnerKinds.Clinic) throw new ForbiddenException($"Дія «{action}» доступна лише в порталі клініки-клієнта.");
    }

    public object Me(LabPartnerAccess a) => new
    {
        a.Kind, kindLabel = PartnerKinds.Label(a.Kind), a.SubjectId, a.SubjectName, a.IssuedTo, a.ExpiresAt,
        canCreateOrders = a.Kind == PartnerKinds.Clinic, canPrintLabels = a.Kind == PartnerKinds.Clinic, canSeeInvoices = a.Kind == PartnerKinds.Clinic
    };

    public async Task<List<object>> OrdersAsync(LabPartnerAccess a, DateTime? from, DateTime? to, string? search)
    {
        var q = OrdersOf(a).AsNoTracking().Include(o => o.Patient).Include(o => o.Tests).AsQueryable();
        if (from.HasValue) q = q.Where(o => o.OrderDatetime >= from.Value);
        if (to.HasValue) { var toEx = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.AddDays(1) : to.Value; q = q.Where(o => o.OrderDatetime < toEx); }
        var list = await q.OrderByDescending(o => o.OrderDatetime).Take(500).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(o => ConfidentialPolicy.PrintedPatientName(o).Contains(s, StringComparison.OrdinalIgnoreCase) || o.OrderNumber.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (o.ReferrerNumber ?? "").Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var ids = list.Select(o => o.Id).ToList();
        var critical = await _db.CriticalAlerts.AsNoTracking().Where(c => ids.Contains(c.OrderId)).Select(c => c.OrderId).Distinct().ToListAsync();
        return list.Select(o => (object)new
        {
            o.Id, o.OrderNumber, o.OrderDatetime, o.Status, portalStatus = ProgressiveReleaseService.PortalStatus(o), progress = ProgressiveReleaseService.Progress(o),
            patientName = ConfidentialPolicy.PrintedPatientName(o), birthDate = o.IsAnonymous ? null : o.Patient?.Birthday, clinicNumber = o.ReferrerNumber, doctor = o.ReferrerDoctorName, o.IsUrgentCito, o.IsAnonymous,
            hasCritical = critical.Contains(o.Id), reportReady = o.Tests.Any(t => t.ReleasedAt != null)
        }).ToList();
    }

    public async Task<object> OrderAsync(LabPartnerAccess a, string id)
    {
        var order = await OrdersOf(a).AsNoTracking().Select(o => o.Id).FirstOrDefaultAsync(o => o == id) ?? throw NotFoundException.For("Замовлення", id);
        var full = await _orders.FullQuery().AsNoTracking().FirstAsync(o => o.Id == order);
        // FR-REF-005: дані замовлення клініці-направнику — лише за згодою пацієнта (якщо клініка вимагає згоду)
        await OrderConsentService.EnsureAsync(_db, full.Id, full.OrderNumber, ConsentRecipients.Clinic);
        // FR-GAP-004.4: конфіденційні значення в порталі клініки — лише якщо договір клієнта дозволяє (lab_payer.allow_confidential_portal); анонімні — ніколи
        var reveal = a.Kind == PartnerKinds.Clinic && !full.IsAnonymous
            && await _db.Payers.AsNoTracking().AnyAsync(p => p.Id == full.PayerId && p.AllowConfidentialPortal);
        var node = JsonSerializer.SerializeToNode(ProgressiveReleaseService.PortalOrder(full, includeTests: true, await ReadyDatePlanner.LoadContextAsync(_db), reveal), NodeOptions)!.AsObject();
        node["patientName"] = ConfidentialPolicy.PrintedPatientName(full);
        node["birthDate"] = full.IsAnonymous ? null : full.Patient?.Birthday;
        node["clinicNumber"] = full.ReferrerNumber;
        return node;
    }

    public async Task<(byte[]? Pdf, string? Html, string FileName)> ReportAsync(LabPartnerAccess a, string id, string host)
    {
        var order = await _db.Orders.AsNoTracking().Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == id && (a.Kind == PartnerKinds.Doctor ? o.DoctorId == a.SubjectId : o.PayerId == a.SubjectId))
            ?? throw NotFoundException.For("Замовлення", id);
        if (!order.Tests.Any(t => t.ReleasedAt != null)) throw new ConflictException("Результати ще не видано");
        await OrderConsentService.EnsureAsync(_db, order.Id, order.OrderNumber, ConsentRecipients.Clinic);
        var variant = ResultPublicationService.IsPublished(order) ? "final" : "preliminary";
        _audit.Log("PARTNER_REPORT", "lab_order", order.Id, null, new { a.Kind, a.SubjectName });
        await _db.SaveChangesAsync();
        var pdf = await _reports.PdfAsync(id, host, variant);
        return pdf != null ? (pdf, null, $"results-{order.OrderNumber}.pdf") : (null, await _reports.HtmlAsync(id, host, variant), $"results-{order.OrderNumber}.html");
    }

    public async Task<List<object>> CriticalAsync(LabPartnerAccess a, int days)
    {
        var since = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 90));
        var orderIds = OrdersOf(a).Select(o => o.Id);
        var alerts = await _db.CriticalAlerts.AsNoTracking().Where(c => orderIds.Contains(c.OrderId) && c.DetectedAt >= since).OrderByDescending(c => c.DetectedAt).Take(200).ToListAsync();
        var oids = alerts.Select(c => c.OrderId).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Include(o => o.Patient).Where(o => oids.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        var codes = alerts.Select(c => c.TestCode).Distinct().ToList();
        var names = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).ToDictionaryAsync(t => t.Code, t => t.Name);
        return alerts.Select(c =>
        {
            orders.TryGetValue(c.OrderId, out var o);
            return (object)new
            {
                c.Id, c.OrderId, orderNumber = o?.OrderNumber, patientName = ConfidentialPolicy.PrintedPatientName(o), c.TestCode, testName = names.TryGetValue(c.TestCode, out var n) ? n : c.TestCode,
                c.Flag, flagLabel = c.Flag.Contains('H') ? "Критично високе" : c.Flag.Contains('L') ? "Критично низьке" : "Критичне", c.DetectedAt, c.Status,
                statusLabel = CriticalAlertStatuses.Label(c.Status)
            };
        }).ToList();
    }

    public async Task<object> CatalogAsync(LabPartnerAccess a)
    {
        RequireClinic(a, "Перелік досліджень");
        var profiles = await _db.Profiles.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).Select(p => new { p.Code, p.Name }).ToListAsync();
        var tests = await _db.Tests.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name).Select(t => new { t.Code, t.Name }).ToListAsync();
        return new { profiles, tests };
    }

    public async Task<object> CreateOrderAsync(LabPartnerAccess a, PartnerOrderRequest req)
    {
        RequireClinic(a, "Створення замовлення");
        if (string.IsNullOrWhiteSpace(req.LastName) || string.IsNullOrWhiteSpace(req.FirstName) || req.BirthDate == null)
            throw ValidationException.Field("lastName", "Прізвище, ім'я та дата народження пацієнта обов'язкові");
        var codes = req.Codes.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList();
        if (codes.Count == 0) throw ValidationException.Field("codes", "Оберіть хоча б одне дослідження");
        var client = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == a.SubjectId && p.Kind == PayerKinds.Clinic && p.RecordState != RecordStates.Deleted)
            ?? throw new ForbiddenException("Клієнта (клініку) цього ключа не знайдено або архівовано. Зверніться до лабораторії.");
        var profiles = await _db.Profiles.AsNoTracking().Where(p => p.IsActive && codes.Contains(p.Code)).Select(p => p.Code).ToListAsync();
        var tests = await _db.Tests.AsNoTracking().Where(t => t.IsActive && codes.Contains(t.Code)).Select(t => t.Code).ToListAsync();
        var unknown = codes.Where(c => !profiles.Contains(c) && !tests.Contains(c)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("codes", $"Невідомі коди досліджень: {string.Join(", ", unknown)}");
        var lastName = req.LastName.Trim(); var firstName = req.FirstName.Trim();
        var bd = req.BirthDate.Value.Date;
        var existing = await _db.Patients.AsNoTracking().Where(p => p.LastName == lastName && p.Name == firstName && p.Birthday != null && p.Birthday.Value.Date == bd).Select(p => p.Id).FirstOrDefaultAsync();
        var gender = (req.Gender ?? "U").Trim().ToUpperInvariant();
        var create = new CreateOrderRequest
        {
            PatientId = existing,
            NewPatient = existing == null ? new NewPatientRequest { LastName = lastName, FirstName = firstName, SecondName = req.MiddleName?.Trim(), BirthDate = DateTime.SpecifyKind(bd, DateTimeKind.Utc), Gender = gender, Phone = req.Phone } : null,
            ReferralType = ReferralTypes.ExternalClinic, ReferrerOrganizationName = client.OrganizationName ?? client.Name, ReferrerOrganizationEdrpou = client.Edrpou,
            ReferrerDoctorName = req.DoctorName?.Trim(), ReferrerNumber = req.ClinicNumber?.Trim(), PayerId = client.Id, IsUrgentCito = req.IsCito, ClinicalNotes = req.ClinicalNotes,
            ProfileIds = codes.Where(c => profiles.Contains(c)).ToList(), TestIds = codes.Where(c => !profiles.Contains(c) && tests.Contains(c)).ToList()
        };
        var order = await _orders.BuildOrderAsync(create);
        _audit.Log("PARTNER_CREATE_ORDER", "lab_order", order.Id, null, new { a.Kind, a.SubjectName, a.KeyHint, order.OrderNumber, codes });
        await _db.SaveChangesAsync();
        return new { order.Id, order.OrderNumber, order.Status, order.PayerAmount, order.PatientAmount };
    }

    public async Task<List<LabelDto>> LabelsAsync(LabPartnerAccess a, string orderId)
    {
        RequireClinic(a, "Друк етикеток");
        await OrderOfAsync(a, orderId);
        return await _samples.LabelsForOrderAsync(orderId);
    }

    public async Task<List<object>> InvoicesAsync(LabPartnerAccess a)
    {
        RequireClinic(a, "Акти та рахунки");
        return (await _clients.InvoicesAsync(a.SubjectId)).Select(i =>
        {
            var node = JsonSerializer.SerializeToNode(i, NodeOptions)!.AsObject();
            node.Remove("printUrl");
            return (object)node;
        }).ToList();
    }

    public async Task<string> InvoiceHtmlAsync(LabPartnerAccess a, string invoiceId)
    {
        RequireClinic(a, "Друк акта/рахунку");
        if (!await _db.Invoices.AnyAsync(i => i.Id == invoiceId && i.PayerId == a.SubjectId)) throw NotFoundException.For("Рахунок", invoiceId);
        return await _billing.InvoiceHtmlAsync(invoiceId);
    }
}

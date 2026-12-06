// Пацієнти (локальна картка МІС): CRUD, історія, тренди; налаштування лабораторії; нумератори
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PatientService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly MedLinkBridge.IMisRecords _records;

    // Створення, зміна й видалення пацієнтів — через IMisRecords: у режимі моста з МІС пацієнтів веде МІС (409, код MIS_OWNED).
    public PatientService(LisDbContext db, IAuditService audit, MedLinkBridge.IMisRecords records) { _db = db; _audit = audit; _records = records; }

    public async Task<PagedResult<PatientDto>> SearchAsync(string? search, PagingQuery paging)
    {
        var q = _db.Patients.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            var byIpn = PersonalDataAccess.Level == PersonalDataLevel.Full;
            // FR-REG-010: ПІБ — підрядок без урахування регістру (ILIKE + варіанти регістру: колація БД може не знати кирилиці);
            // телефон — за цифрами незалежно від форматування («067 123-45-67» знаходиться за «0671234567»); ІПН — за підрядком
            var like = "%" + EscapeLike(s) + "%";
            var lower = s.ToLowerInvariant(); var upper = s.ToUpperInvariant();
            var title = lower.Length == 0 ? lower : char.ToUpperInvariant(lower[0]) + lower[1..];
            var digits = new string(s.Where(char.IsDigit).ToArray());
            var phonePattern = digits.Length >= 3 ? "%" + string.Join("%", digits.ToCharArray()) + "%" : null;
            q = q.Where(p => (p.Caption != null && (EF.Functions.ILike(p.Caption, like) || p.Caption.Contains(s) || p.Caption.Contains(lower) || p.Caption.Contains(upper) || p.Caption.Contains(title)))
                             || (p.Phone != null && (p.Phone.Contains(s) || (phonePattern != null && EF.Functions.Like(p.Phone, phonePattern))))
                             || (byIpn && p.Ipn != null && (p.Ipn.Contains(s) || (digits.Length >= 3 && p.Ipn.Contains(digits)))));
        }
        var paged = await q.OrderBy(p => p.Caption).ToPagedAsync(paging);
        return new PagedResult<PatientDto> { Total = paged.Total, Page = paged.Page, PageSize = paged.PageSize, Items = paged.Items.Select(p => DtoMapper.ToDto(p)).ToList() };
    }

    private static string EscapeLike(string s) => s.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

    public async Task<OrdPatient> LoadAsync(string id) => await _db.Patients.FirstOrDefaultAsync(p => p.Id == id && p.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Пацієнт", id);
    public async Task<PatientDto> GetAsync(string id) => DtoMapper.ToDto(await LoadAsync(id));

    public async Task<PatientDto> CreateAsync(NewPatientRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.LastName) || string.IsNullOrWhiteSpace(req.FirstName)) throw new ValidationException("Прізвище та ім'я обов'язкові");
        req.Gender = OrderService.NormalizeGender(req.Gender);
        var p = _records.AddPatient(req);
        _audit.Log("CREATE", "ord_patient", p.Id, null, req);
        await _db.SaveChangesAsync();
        return DtoMapper.ToDto(p);
    }

    public async Task<PatientDto> UpdateAsync(string id, NewPatientRequest req)
    {
        var p = await LoadAsync(id);
        var before = MedLinkPeople.ToDto(p);
        if (PersonalDataAccess.Level != PersonalDataLevel.Full || (req.TaxId?.Contains('*') ?? false)) req.TaxId = null;
        if (!string.IsNullOrWhiteSpace(req.Gender)) req.Gender = OrderService.NormalizeGender(req.Gender);
        _records.UpdatePatient(p, req);
        _audit.Log("UPDATE", "ord_patient", p.Id, before, req);
        await _db.SaveChangesAsync();
        return DtoMapper.ToDto(p);
    }

    public async Task DeleteAsync(string id)
    {
        var p = await LoadAsync(id);
        if (await _db.Orders.AnyAsync(o => o.PatientId == id)) throw new ConflictException("Пацієнт має замовлення — видалення неможливе (картку деактивовано)");
        await _records.RemovePatientAsync(p);
        _audit.Log("DELETE", "ord_patient", id, new { p.Caption }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<object> HistoryAsync(string patientId, bool releasedOnly)
    {
        await LoadAsync(patientId);
        var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Order).Include(t => t.Test).Include(t => t.Result).Include(t => t.Profile)
            .Where(t => t.Order!.PatientId == patientId && t.Result != null && (!releasedOnly || (t.ReleasedAt != null && !t.Order.IsAnonymous && !t.Test!.IsConfidential && (t.Profile == null || !t.Profile.IsConfidential))) && t.Status != OrderTestStatuses.Rejected)
            .OrderByDescending(t => t.Order!.OrderDatetime).ToListAsync();
        var byTest = tests.GroupBy(t => t.TestCode).Select(g =>
        {
            var ordered = g.OrderBy(t => t.Result!.EnteredAt).ToList();
            var last = ordered.Last(); var prev = ordered.Count > 1 ? ordered[^2] : null;
            return new
            {
                testCode = g.Key, testName = last.TestName, unit = last.Result!.Unit, count = g.Count(), lastValue = DtoMapper.FormatValue(last.Result.NumericValue, last.Result.StringValue, last.Test?.DecimalPlaces ?? 2),
                lastAt = last.Result.EnteredAt, lastFlag = last.Result.Flag, referenceDisplay = last.Result.ReferenceDisplay,
                trend = prev?.Result?.NumericValue != null && last.Result.NumericValue != null ? (last.Result.NumericValue > prev.Result.NumericValue ? "UP" : last.Result.NumericValue < prev.Result.NumericValue ? "DOWN" : "SAME") : null,
                hasTrendChart = ordered.Count(t => t.Result!.NumericValue != null) >= 2
            };
        }).OrderBy(x => x.testCode).ToList();
        var orders = tests.GroupBy(t => t.Order!).Select(g => new { g.Key.Id, g.Key.OrderNumber, g.Key.OrderDatetime, g.Key.Status, g.Key.ReleasedAt, profiles = g.Select(t => t.Profile?.Name).Where(n => n != null).Distinct(), tests = g.Count(), abnormal = g.Count(t => Core.Clinical.ResultFlags.IsAbnormal(t.Result!.Flag)) }).OrderByDescending(o => o.OrderDatetime).ToList();
        return new { patientId, orders, tests = byTest };
    }

    public async Task<List<object>> TrendAsync(string patientId, string testCode, bool releasedOnly)
    {
        await LoadAsync(patientId);
        var results = await _db.Results.AsNoTracking().Include(r => r.OrderTest).ThenInclude(t => t!.Order)
            .Where(r => r.OrderTest!.TestCode == testCode && r.OrderTest.Order!.PatientId == patientId && r.OrderTest.Status != OrderTestStatuses.Rejected && (!releasedOnly || (r.OrderTest.Order.Status == OrderStatuses.Released && !r.OrderTest.Order.PublishPending)))
            .OrderBy(r => r.EnteredAt).ToListAsync();
        return results.Select(r => new { at = r.EnteredAt, value = r.NumericValue, stringValue = r.StringValue, normLow = r.NormLow, normHigh = r.NormHigh, flag = r.Flag, unit = r.Unit, orderNumber = r.OrderTest?.Order?.OrderNumber, orderId = r.OrderTest?.OrderId }).ToList<object>();
    }
}

public sealed class LabSettingsRequest
{
    public string? Name { get; set; }
    public string? Edrpou { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LicenseNumber { get; set; }
    public string? LogoBase64 { get; set; }
    public string? DirectorName { get; set; }
    public string? WorkingHours { get; set; }
    public string? OrderNumberMask { get; set; }
    public string? BarcodePrefix { get; set; }
    public string? ReportFooter { get; set; }
    public string? PanicPhone { get; set; }
    public double? ColdChainMinC { get; set; }
    public double? ColdChainMaxC { get; set; }
    public string? LabelPrinterHost { get; set; }
    public int? LabelPrinterPort { get; set; }
    public string? LabelPrinterName { get; set; }
    public Dictionary<string, bool>? ReportTemplates { get; set; }
    public string? ReportLanguage { get; set; }
    public string? EhealthClientId { get; set; }
    public string? EhealthLegalEntityId { get; set; }
    public bool? BlockOnExpiredCalibration { get; set; }
    /// <summary>E2: WARN | BLOCK.</summary>
    public string? QcEnforcementMode { get; set; }
    public bool? QcRerouteOnFail { get; set; }
    /// <summary>F1: прийом з PENDING одним скануванням.</summary>
    public bool? ReceiveAllowsUncollected { get; set; }
    /// <summary>F1: джерела, для яких етап прийому пропускається (коди через кому).</summary>
    public string? SkipReceptionSources { get; set; }
    public int? CalibrationWarnDays { get; set; }
    public Dictionary<string, bool>? Modules { get; set; }
    public bool? AcceptLongBarcodes { get; set; }
    /// <summary>Точка перевірки допуску: VERIFY | ENTRY | BOTH (FR-GAP-040).</summary>
    public string? CompetencyCheckPoint { get; set; }
    /// <summary>Система одиниць на бланку: AS_ENTERED | SI | TRADITIONAL (FR-GAP-051).</summary>
    public string? ReportUnitSystem { get; set; }
    public string? IdentificationScheme { get; set; }
    public bool? PreprintedBarcodes { get; set; }
    public int? CourierMaxTransitMinutes { get; set; }
    public int? ResultAcceptWindowDays { get; set; }
    public bool? LockClosedOrders { get; set; }
    public bool? RequireDoctorVerification { get; set; }
    public bool? ReagentWriteOff { get; set; }
    public bool? CriticalNotifyEnabled { get; set; }
    /// <summary>FR-GAP-004.4: що пацієнт отримує, якщо весь результат конфіденційний: NONE | CONTACT_DOCTOR («зверніться до лікаря»).</summary>
    public string? ConfidentialPatientNotice { get; set; }
    public int? CriticalEscalationMinutes { get; set; }
    public string? CriticalEscalationEmployeeId { get; set; }
    public string? CompetencyCheckMode { get; set; }
    public bool? SimplifiedProcess { get; set; }
    public bool? RequireCollectChecklist { get; set; }
    /// <summary>Два ідентифікатори пацієнта при заборі обов'язкові (FR-GAP-002).</summary>
    public bool? RequireTwoPatientIdentifiers { get; set; }
    /// <summary>Вікно виявлення дублікатів призначень, год (0 — вимкнено; 24 — доба, 168 — тиждень) (FR-GAP-055).</summary>
    public int? DuplicateOrderWindowHours { get; set; }
    /// <summary>Передача даних третім сторонам лише за згодою пацієнта (FR-REF-005).</summary>
    public bool? RequireTransferConsent { get; set; }
    public bool? ProgressiveRelease { get; set; }
    public bool? ConclusionTemplatesEnabled { get; set; }
    public string? ResultPublishOn { get; set; }
    public string? MisOpenUrlTemplate { get; set; }
    public string? BloodGroupTestCodes { get; set; }
    public bool? BloodGroupJournalOnlyVerified { get; set; }
    public string? RhTestCodes { get; set; }
    public string? PathDoubleSignTypes { get; set; }
    /// <summary>Перехідний період SMED-8714: дзеркалити прийняту справу візитом у кабінеті SimplexMED (FR-PAT-009).</summary>
    public bool? PathologyMirrorToSimplexCabinet { get; set; }
}

public sealed class NumeratorRequest
{
    public string? Name { get; set; }
    public string? Mask { get; set; }
    public long? CurrentValue { get; set; }
    public bool? ResetByPeriod { get; set; }
}

public sealed class SettingsService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public SettingsService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    public async Task<LabSettings> GetAsync() => await _db.LabSettingsAsync() ?? new LabSettings();

    private static string? EhealthSetting(string value, string field)
    {
        var v = value.Trim();
        if (v.Length == 0) return null;
        if (v.Length > 64) throw ValidationException.Field(field, "Ідентифікатор ЕСОЗ: не більше 64 символів");
        return v;
    }

    public async Task<LabSettings> UpdateAsync(LabSettingsRequest req)
    {
        var s = await _db.Settings.FirstOrDefaultAsync();
        if (s == null) { s = new LabSettings(); _db.Settings.Add(s); }
        var r = await _db.Requisites.FirstOrDefaultAsync();
        if (r == null) { r = new TnRequisites { LegalName = s.Name }; _db.Requisites.Add(r); }
        s.Name = r.LegalName; s.Edrpou = r.Edrpou; s.Address = r.Address; s.Phone = r.Phone; s.Email = r.Email; s.LicenseNumber = r.LicenseNumber; s.LogoBase64 = r.LogoUrl;
        var before = new { s.Name, s.Edrpou, s.Address, s.Phone, s.Email, s.LicenseNumber, s.DirectorName, s.OrderNumberMask, s.PanicPhone, s.ColdChainMinC, s.ColdChainMaxC, modules = LabModules.Map(s), s.IdentificationScheme, s.PreprintedBarcodes, s.ResultAcceptWindowDays, s.LockClosedOrders, s.RequireDoctorVerification };
        if (req.Name != null) s.Name = req.Name; if (req.Edrpou != null) s.Edrpou = req.Edrpou; if (req.Address != null) s.Address = req.Address; if (req.Phone != null) s.Phone = req.Phone;
        if (req.Email != null) s.Email = req.Email; if (req.LicenseNumber != null) s.LicenseNumber = req.LicenseNumber; if (req.LogoBase64 != null) s.LogoBase64 = req.LogoBase64;
        if (req.DirectorName != null) s.DirectorName = req.DirectorName; if (req.WorkingHours != null) s.WorkingHours = req.WorkingHours; if (req.BarcodePrefix != null) s.BarcodePrefix = req.BarcodePrefix;
        if (req.ReportFooter != null) s.ReportFooter = req.ReportFooter; if (req.PanicPhone != null) s.PanicPhone = req.PanicPhone;
        if (req.ColdChainMinC.HasValue) s.ColdChainMinC = req.ColdChainMinC.Value; if (req.ColdChainMaxC.HasValue) s.ColdChainMaxC = req.ColdChainMaxC.Value;
        if (req.LabelPrinterHost != null) s.LabelPrinterHost = req.LabelPrinterHost; if (req.LabelPrinterPort.HasValue) s.LabelPrinterPort = req.LabelPrinterPort.Value; if (req.LabelPrinterName != null) s.LabelPrinterName = req.LabelPrinterName;
        if (req.BlockOnExpiredCalibration.HasValue) s.BlockOnExpiredCalibration = req.BlockOnExpiredCalibration.Value;
        if (req.QcEnforcementMode != null)
        {
            if (!QcEnforcementModes.All.Contains(req.QcEnforcementMode)) throw ValidationException.Field("qcEnforcementMode", "Режим ВКЯ: WARN (лише попередження) або BLOCK (блокування)");
            s.QcEnforcementMode = req.QcEnforcementMode;
        }
        if (req.QcRerouteOnFail.HasValue) s.QcRerouteOnFail = req.QcRerouteOnFail.Value;
        if (req.ReceiveAllowsUncollected.HasValue) s.ReceiveAllowsUncollected = req.ReceiveAllowsUncollected.Value;
        if (req.SkipReceptionSources != null) s.SkipReceptionSources = string.Join(",", req.SkipReceptionSources.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(ReferralSources.All.Contains).Distinct());
        if (req.CalibrationWarnDays.HasValue) s.CalibrationWarnDays = Math.Clamp(req.CalibrationWarnDays.Value, 0, 90);
        if (req.SimplifiedProcess.HasValue) s.SimplifiedProcess = req.SimplifiedProcess.Value;
        if (req.AcceptLongBarcodes.HasValue && req.AcceptLongBarcodes.Value != s.AcceptLongBarcodes)
        {
            s.AcceptLongBarcodes = req.AcceptLongBarcodes.Value;
            await BumpAllConnectorConfigsAsync();
        }
        if (req.ResultAcceptWindowDays.HasValue)
        {
            if (req.ResultAcceptWindowDays.Value is < 0 or > 365) throw ValidationException.Field("resultAcceptWindowDays", "Вікно прийому результатів: від 0 (без обмеження) до 365 діб");
            s.ResultAcceptWindowDays = req.ResultAcceptWindowDays.Value;
        }
        if (req.LockClosedOrders.HasValue) s.LockClosedOrders = req.LockClosedOrders.Value;
        if (req.RequireDoctorVerification.HasValue) s.RequireDoctorVerification = req.RequireDoctorVerification.Value;
        if (req.ReagentWriteOff.HasValue) s.ReagentWriteOff = req.ReagentWriteOff.Value;
        if (req.CriticalNotifyEnabled.HasValue) s.CriticalNotifyEnabled = req.CriticalNotifyEnabled.Value;
        if (req.ConfidentialPatientNotice != null)
        {
            var notice = req.ConfidentialPatientNotice.Trim().ToUpperInvariant();
            if (notice is not ("NONE" or "CONTACT_DOCTOR")) throw ValidationException.Field("confidentialPatientNotice", "Повідомлення пацієнту: NONE або CONTACT_DOCTOR");
            s.ConfidentialPatientNotice = notice;
        }
        if (req.CriticalEscalationMinutes.HasValue)
        {
            if (req.CriticalEscalationMinutes.Value is < 1 or > 1440) throw ValidationException.Field("criticalEscalationMinutes", "Час до ескалації: від 1 до 1440 хвилин");
            s.CriticalEscalationMinutes = req.CriticalEscalationMinutes.Value;
        }
        if (req.CriticalEscalationEmployeeId != null)
        {
            var head = req.CriticalEscalationEmployeeId.Trim();
            if (head.Length > 0 && !await _db.Employees.AnyAsync(e => e.Id == head)) throw ValidationException.Field("criticalEscalationEmployeeId", "Оберіть завідувача КДЛ зі списку співробітників");
            s.CriticalEscalationEmployeeId = head.Length == 0 ? null : head;
        }
        if (req.CompetencyCheckMode != null)
        {
            var mode = req.CompetencyCheckMode.Trim().ToUpperInvariant();
            if (!CompetencyModes.All.Contains(mode)) throw ValidationException.Field("competencyCheckMode", "Перевірка допусків: OFF (не перевіряти), EXPIRED (блокувати прострочені) або STRICT (лише з чинним допуском)");
            s.CompetencyCheckMode = mode;
        }
        if (req.RequireCollectChecklist.HasValue) s.RequireCollectChecklist = req.RequireCollectChecklist.Value;
        if (req.RequireTwoPatientIdentifiers.HasValue) s.RequireTwoPatientIdentifiers = req.RequireTwoPatientIdentifiers.Value;
        if (req.RequireTransferConsent.HasValue) s.RequireTransferConsent = req.RequireTransferConsent.Value;
        if (req.PathologyMirrorToSimplexCabinet.HasValue) s.PathologyMirrorToSimplexCabinet = req.PathologyMirrorToSimplexCabinet.Value;
        if (req.DuplicateOrderWindowHours.HasValue)
        {
            if (req.DuplicateOrderWindowHours.Value is < 0 or > 24 * 90) throw ValidationException.Field("duplicateOrderWindowHours", "Вікно дублікатів: 0 (вимкнено) … 2160 год");
            s.DuplicateOrderWindowHours = req.DuplicateOrderWindowHours.Value;
        }
        if (req.ProgressiveRelease.HasValue) s.ProgressiveRelease = req.ProgressiveRelease.Value;
        if (req.ConclusionTemplatesEnabled.HasValue) s.ConclusionTemplatesEnabled = req.ConclusionTemplatesEnabled.Value;
        if (req.CompetencyCheckPoint != null)
        {
            var point = req.CompetencyCheckPoint.Trim().ToUpperInvariant();
            if (!CompetencyCheckPoints.All.Contains(point)) throw ValidationException.Field("competencyCheckPoint", "Точка перевірки допуску: VERIFY (верифікація), ENTRY (введення результату) або BOTH");
            s.CompetencyCheckPoint = point;
        }
        if (req.ReportUnitSystem != null)
        {
            var us = req.ReportUnitSystem.Trim().ToUpperInvariant();
            if (!ReportUnitSystems.All.Contains(us)) throw ValidationException.Field("reportUnitSystem", "Система одиниць на бланку: AS_ENTERED (як введено), SI або TRADITIONAL");
            s.ReportUnitSystem = us;
        }
        if (req.MisOpenUrlTemplate != null) s.MisOpenUrlTemplate = MisOpenUrl.ValidateTemplate(req.MisOpenUrlTemplate);
        if (req.BloodGroupTestCodes != null) s.BloodGroupTestCodes = BloodGroupJournalService.NormalizeCodes(req.BloodGroupTestCodes, "bloodGroupTestCodes", "BLOOD_ABO");
        if (req.BloodGroupJournalOnlyVerified.HasValue) s.BloodGroupJournalOnlyVerified = req.BloodGroupJournalOnlyVerified.Value;
        if (req.RhTestCodes != null) s.RhTestCodes = BloodGroupJournalService.NormalizeCodes(req.RhTestCodes, "rhTestCodes", "RH_FACTOR");
        if (req.Modules != null)
            foreach (var (code, on) in req.Modules)
                switch (LabModules.Normalize(code))
                {
                    case LabModules.Qc: s.ModuleQc = on; break;
                    case LabModules.Reagents: s.ModuleReagents = on; break;
                    case LabModules.Biobank: s.ModuleBiobank = on; break;
                    case LabModules.Microbiology: s.ModuleMicrobiology = on; break;
                    case LabModules.Preanalytics: s.ModulePreanalytics = on; break;
                    case LabModules.PathologyExt: s.ModulePathologyExt = on; break;
                    case LabModules.Queue: s.ModuleQueue = on; break;
                    case LabModules.DoctorPortal: s.ModuleDoctorPortal = on; break;
                    case LabModules.ClinicPortal: s.ModuleClinicPortal = on; break;
                    case LabModules.Finance: s.ModuleFinance = on; break;
                    case LabModules.BloodGroupJournal: s.ModuleBloodGroupJournal = on; break;
                    default: throw ValidationException.Field("modules", $"Невідомий модуль «{code}». Допустимі: {string.Join(", ", LabModules.Known)}");
                }
        if (req.IdentificationScheme != null)
        {
            var scheme = req.IdentificationScheme.Trim().ToUpperInvariant();
            if (!IdentificationSchemes.All.Contains(scheme)) throw ValidationException.Field("identificationScheme", "Схема ідентифікації: TUBE_UNIQUE (унікальний на пробірку) або ORDER_PLUS_SUFFIX (штрихкод замовлення + суфікс)");
            s.IdentificationScheme = scheme;
        }
        if (req.PreprintedBarcodes.HasValue) s.PreprintedBarcodes = req.PreprintedBarcodes.Value;
        if (req.CourierMaxTransitMinutes.HasValue)
        {
            if (req.CourierMaxTransitMinutes.Value is < 10 or > 2880) throw ValidationException.Field("courierMaxTransitMinutes", "Час у дорозі: від 10 до 2880 хвилин");
            s.CourierMaxTransitMinutes = req.CourierMaxTransitMinutes.Value;
        }
        if (s.IdentificationScheme == IdentificationSchemes.OrderPlusSuffix && !s.AcceptLongBarcodes)
            throw ValidationException.Field("identificationScheme", "Схема «штрихкод замовлення + суфікс» дає довгі штрихкоди: спершу ввімкніть прийом довгого штрихкоду від приладів (acceptLongBarcodes), інакше прилади обріжуть код до 8 символів і проби зіллються");
        if (req.PathDoubleSignTypes != null) s.PathDoubleSignTypes = PathDoubleSign.Normalize(req.PathDoubleSignTypes);
        if (req.ResultPublishOn != null) s.ResultPublishOn = ResultPublishModes.Normalize(req.ResultPublishOn);
        if (req.ReportTemplates != null) { var rt = s.ReportTemplates; foreach (var kv in req.ReportTemplates) rt[kv.Key] = kv.Value; s.ReportTemplates = rt; }
        var tenantSettings = await _db.TenantSettings.FirstOrDefaultAsync();
        if (req.ReportLanguage != null)
        {
            var language = ReportService.NormalizeLang(req.ReportLanguage) ?? throw ValidationException.Field("reportLanguage", "Мова бланка: uk, en або both");
            if (tenantSettings == null) { tenantSettings = new TnSettings(); _db.TenantSettings.Add(tenantSettings); }
            tenantSettings.ReportLanguage = language;
        }
        s.ReportLanguage = string.IsNullOrWhiteSpace(tenantSettings?.ReportLanguage) ? "uk" : tenantSettings.ReportLanguage;
        if (req.EhealthClientId != null || req.EhealthLegalEntityId != null)
        {
            if (tenantSettings == null) { tenantSettings = new TnSettings(); _db.TenantSettings.Add(tenantSettings); }
            if (req.EhealthClientId != null) tenantSettings.EhealthClientId = EhealthSetting(req.EhealthClientId, "ehealthClientId");
            if (req.EhealthLegalEntityId != null) tenantSettings.EhealthLegalEntityId = EhealthSetting(req.EhealthLegalEntityId, "ehealthLegalEntityId");
        }
        s.EhealthClientId = tenantSettings?.EhealthClientId;
        s.EhealthLegalEntityId = tenantSettings?.EhealthLegalEntityId;
        if (!string.IsNullOrWhiteSpace(req.OrderNumberMask))
        {
            if (!req.OrderNumberMask.Contains("{0")) throw ValidationException.Field("orderNumberMask", "Маска має містити лічильник, напр. {yyMM}-{000000}");
            s.OrderNumberMask = req.OrderNumberMask;
            var num = await _db.Numerators.FirstOrDefaultAsync(n => n.Code == NumeratorService.OrderNumerator);
            if (num != null) num.Mask = req.OrderNumberMask;
        }
        r.LegalName = s.Name; r.Edrpou = s.Edrpou; r.Address = s.Address; r.Phone = s.Phone; r.Email = s.Email; r.LicenseNumber = s.LicenseNumber; r.LogoUrl = s.LogoBase64;
        _audit.Log("UPDATE", "lab_settings", s.Id, before, req);
        await _db.SaveChangesAsync();
        return s;
    }

    public static object ClinicRulesSnapshot(LabSettings s) => new
    {
        s.SimplifiedProcess, s.QcEnforcementMode, s.QcRerouteOnFail, s.ReceiveAllowsUncollected, s.SkipReceptionSources, s.ResultAcceptWindowDays, s.LockClosedOrders, s.RequireDoctorVerification, s.ReagentWriteOff, s.RequireCollectChecklist, s.RequireTwoPatientIdentifiers, s.DuplicateOrderWindowHours, s.RequireTransferConsent, s.ProgressiveRelease, s.ConclusionTemplatesEnabled, modules = LabModules.Map(s), s.ResultPublishOn, s.ClinicProfile,
        s.CriticalNotifyEnabled, s.ConfidentialPatientNotice, s.CriticalEscalationMinutes, s.CompetencyCheckMode, s.CompetencyCheckPoint, s.ReportUnitSystem, s.IdentificationScheme, s.PreprintedBarcodes, s.PathDoubleSignTypes,
        s.BloodGroupTestCodes, s.RhTestCodes, s.BloodGroupJournalOnlyVerified, misOpenConfigured = !string.IsNullOrWhiteSpace(s.MisOpenUrlTemplate)
    };

    public static List<object> Profiles() => ClinicProfiles.All.Select(p =>
    {
        var preview = new LabSettings();
        p.Apply(preview);
        return (object)new { p.Code, p.Caption, p.Description, rules = ClinicRulesSnapshot(preview) };
    }).ToList();

    public async Task<LabSettings> ApplyProfileAsync(string code)
    {
        var profile = ClinicProfiles.Find(code) ?? throw NotFoundException.For("Профіль налаштувань", code);
        var s = await _db.Settings.FirstOrDefaultAsync();
        if (s == null) { s = new LabSettings(); _db.Settings.Add(s); }
        var before = ClinicRulesSnapshot(s);
        profile.Apply(s);
        s.ClinicProfile = profile.Code;
        _audit.Log("APPLY_PROFILE", "lab_settings", s.Id, before, ClinicRulesSnapshot(s), $"Профіль «{profile.Caption}»");
        await _db.SaveChangesAsync();
        return await GetAsync();
    }

    private async Task BumpAllConnectorConfigsAsync()
    {
        foreach (var c in await _db.Connectors.Where(c => c.Status != LisStateMachine.ConnectorDisabled).ToListAsync())
        {
            c.ConfigVersion++;
            _db.ConnectorCommands.Add(new LabConnectorCommand { ConnectorId = c.Id, Type = "RELOAD_CONFIG" });
        }
    }

    public async Task<List<LabNumerator>> NumeratorsAsync()
    {
        var numerators = await _db.Numerators.AsNoTracking().OrderBy(n => n.Code).ToListAsync();
        foreach (var n in numerators) await FillSequenceAsync(n);
        return numerators;
    }

    private async Task<TnSequence?> FillSequenceAsync(LabNumerator n)
    {
        var rows = await _db.Sequences.Where(s => s.Key == n.Code).ToListAsync();
        var scope = NumeratorService.ScopeKey(n, DateTime.UtcNow);
        var row = rows.FirstOrDefault(s => s.ScopeKey == scope) ?? rows.OrderByDescending(s => s.ScopeKey, StringComparer.Ordinal).FirstOrDefault();
        n.PeriodKey = row?.ScopeKey ?? scope;
        n.CurrentValue = row?.Value ?? 0;
        return row;
    }

    public async Task<LabNumerator> UpdateNumeratorAsync(string code, NumeratorRequest req)
    {
        var n = await _db.Numerators.FirstOrDefaultAsync(x => x.Code == code) ?? throw NotFoundException.For("Нумератор", code);
        var row = await FillSequenceAsync(n);
        var before = new { n.Name, n.Mask, n.CurrentValue, n.ResetByPeriod };
        if (req.Name != null) n.Name = req.Name;
        if (!string.IsNullOrWhiteSpace(req.Mask)) { DictionaryToolsService.ValidateMask(req.Mask); n.Mask = req.Mask; }
        if (req.CurrentValue.HasValue)
        {
            if (row == null) _db.Sequences.Add(new TnSequence { Key = code, ScopeKey = n.PeriodKey!, Value = req.CurrentValue.Value });
            else row.Value = req.CurrentValue.Value;
            n.CurrentValue = req.CurrentValue.Value;
        }
        if (req.ResetByPeriod.HasValue) n.ResetByPeriod = req.ResetByPeriod.Value;
        n.ModifiedOn = DateTime.UtcNow;
        _audit.Log("UPDATE", "lab_numerator", code, before, req);
        await _db.SaveChangesAsync();
        return n;
    }

    public async Task<List<LabCounterView>> CountersAsync()
    {
        var numerators = await _db.Numerators.AsNoTracking().Select(n => n.Code).ToListAsync();
        return await _db.Sequences.AsNoTracking().Where(s => !numerators.Contains(s.Key)).OrderBy(s => s.Key).Select(s => new LabCounterView(s.Key, s.Value)).ToListAsync();
    }
}

public sealed record LabCounterView(string CounterCode, long CounterValue);

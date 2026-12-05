// Замовлення: створення з автопідбором пробірок, редагування, тести, скасування, видача, переходи
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class OrderService
{
    private readonly LisDbContext _db;
    private readonly INumeratorService _numerators;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ICurrentEmployee _current;
    private readonly OrderStateService _state;
    private readonly TubePlanService _tubes;
    private readonly ReferralService _referrals;
    private readonly BillingService _billing;
    private readonly RoutingService _routing;
    private readonly ResultPublicationService _publication;
    private readonly MedLinkBridge.IMisRecords _records;
    /// <summary>Попередження плану пробірок за поточний запит (дозамовлення на взяту пробірку, FR-GAP-054).</summary>
    private readonly List<string> _planWarnings = new();

    private readonly IServiceProvider _services;

    public OrderService(LisDbContext db, INumeratorService numerators, IAuditService audit, IRolePolicy policy, ICurrentEmployee current, OrderStateService state, TubePlanService tubes, ReferralService referrals, BillingService billing, RoutingService routing, ResultPublicationService publication, MedLinkBridge.IMisRecords records, IServiceProvider services)
    {
        _db = db; _numerators = numerators; _audit = audit; _policy = policy; _current = current; _state = state; _tubes = tubes; _referrals = referrals; _billing = billing; _routing = routing; _publication = publication; _records = records; _services = services;
    }

    internal sealed record BuildOptions
    {
        public List<SelectedTest>? Preselected { get; init; }
        public Func<SelectedTest, string?>? ItemOf { get; init; }
        public Action<LabOrder>? Configure { get; init; }
        public bool Propose { get; init; }
    }

    // ------------------------------------------------------------------ queries
    /// <summary>Шапка замовлення з навігаціями «один» (пацієнт, лікар, відділення, направлення, платник); колекції дозавантажує <see cref="LoadChildrenAsync"/>.</summary>
    public IQueryable<LabOrder> HeaderQuery() => _db.Orders
        .Include(o => o.Patient).Include(o => o.Doctor).Include(o => o.Department)
        .Include(o => o.Referral).ThenInclude(r => r!.Status).Include(o => o.PaperReferral).Include(o => o.Payer);

    /// <summary>
    /// Колекції повного графа (нарахування, позиції з показниками, пробірки, тести з довідниками й результатами) — окремими простими запитами за списком замовлень.
    /// Один запит з ~15 Include і AsSplitQuery на PostgreSQL перевищував ліміти злиття з'єднань планувальника й сканував усі тести тенанта (≈6 с на замовлення).
    /// Замовлення мають бути відстежуваними: зв'язки з'єднує виправлення навігацій EF.
    /// </summary>
    public async Task LoadChildrenAsync(IReadOnlyCollection<LabOrder> orders)
    {
        var ids = orders.Select(o => o.Id).Distinct().ToList();
        if (ids.Count == 0) return;
        await _db.OrderCharges.Where(c => ids.Contains(c.OrderId)).ToListAsync();
        await _db.OrderItems.Where(i => ids.Contains(i.OrderId)).Include(i => i.Indicators).ToListAsync();
        await _db.Samples.Where(s => ids.Contains(s.OrderId)).Include(s => s.TubeType).Include(s => s.BiomaterialType).ToListAsync();
        await _db.OrderTests.Where(t => ids.Contains(t.OrderId))
            .Include(t => t.Test).ThenInclude(d => d!.LabSection)
            .Include(t => t.Profile).Include(t => t.AssignedAnalyzer).Include(t => t.Performer)
            .Include(t => t.Result).ThenInclude(r => r!.Analyzer)
            .ToListAsync();
    }

    public async Task<LabOrder> LoadAsync(string id)
    {
        var order = await HeaderQuery().FirstOrDefaultAsync(o => o.Id == id) ?? throw NotFoundException.For("Замовлення", id);
        await LoadChildrenAsync(new[] { order });
        return order;
    }

    /// <summary>Замовлення лише з пробірками й тестами без довідників і результатів — для екранів, яким потрібні статуси (дозволені дії).</summary>
    public async Task<LabOrder> LoadLightAsync(string id)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id) ?? throw NotFoundException.For("Замовлення", id);
        await _db.Samples.Where(s => s.OrderId == id).ToListAsync();
        await _db.OrderTests.Where(t => t.OrderId == id).ToListAsync();
        return order;
    }

    public async Task<OrderDto> GetAsync(string id)
    {
        var order = await LoadAsync(id);
        var dto = DtoMapper.ToDto(order, _policy);
        await SampleExecutors.FillAsync(_db, dto.Samples);
        // FR-GAP-004: перегляд значень конфіденційних тестів і ПІБ анонімного пацієнта — у журнал доступу
        await ConfidentialPolicy.LogReadAsync(_db, _audit, _policy, order.Tests, "order", order);
        return dto;
    }

    public async Task<PagedResult<OrderListItemDto>> ListAsync(string? status, DateTime? from, DateTime? to, bool? cito, string? departmentId,
        string? patientId, string? search, PagingQuery paging, string? profileId = null, string? analyzerId = null)
    {
        var q = _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Department).Include(o => o.Doctor).Where(o => o.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var statuses = status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToUpperInvariant()).ToArray();
            q = q.Where(o => statuses.Contains(o.Status));
        }
        if (from.HasValue) q = q.Where(o => o.OrderDatetime >= from.Value);
        if (to.HasValue) q = q.Where(o => o.OrderDatetime <= to.Value);
        if (cito.HasValue) q = q.Where(o => o.IsUrgentCito == cito.Value);
        if (!string.IsNullOrWhiteSpace(departmentId)) q = q.Where(o => o.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(patientId)) q = q.Where(o => o.PatientId == patientId);
        // послуга (профіль) і аналізатор: замовлення, де є хоча б один показник із цією послугою / цим приладом
        if (!string.IsNullOrWhiteSpace(profileId)) q = q.Where(o => o.Tests.Any(t => t.ProfileId == profileId));
        if (!string.IsNullOrWhiteSpace(analyzerId)) q = q.Where(o => o.Tests.Any(t => t.AssignedAnalyzerId == analyzerId || (t.Result != null && t.Result.AnalyzerId == analyzerId)));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            var byIpn = PersonalDataAccess.Level == PersonalDataLevel.Full;
            q = q.Where(o => o.OrderNumber.Contains(s) || (o.AnonymousCode != null && o.AnonymousCode.Contains(s)) || (o.Patient!.Caption != null && o.Patient.Caption.Contains(s))
                             || (o.Patient.Phone != null && o.Patient.Phone.Contains(s)) || (byIpn && o.Patient.Ipn != null && o.Patient.Ipn.Contains(s))
                             || o.Samples.Any(sm => sm.Barcode.Contains(s))
                             || (o.Referral != null && o.Referral.RefNumber.Contains(s))
                             || (o.PaperReferral != null && o.PaperReferral.RefNumber.Contains(s)));
        }
        q = paging.Sort?.ToLowerInvariant() switch
        {
            "ordernumber" => paging.Desc ? q.OrderByDescending(o => o.OrderNumber) : q.OrderBy(o => o.OrderNumber),
            "status" => paging.Desc ? q.OrderByDescending(o => o.Status) : q.OrderBy(o => o.Status),
            "patient" => paging.Desc ? q.OrderByDescending(o => o.Patient!.Caption) : q.OrderBy(o => o.Patient!.Caption),
            _ => q.OrderByDescending(o => o.IsUrgentCito).ThenByDescending(o => o.OrderDatetime)
        };

        var total = await q.CountAsync();
        var items = await q.Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize)
            .Select(o => new
            {
                o.Id, o.OrderNumber, o.PatientId, PatientName = o.Patient!.Caption ?? "",
                o.Patient.Birthday, o.Patient.Sex, o.OrderDatetime, o.Status, o.IsUrgentCito, o.DepartmentId, DepartmentName = o.Department!.Name, DoctorName = o.Doctor!.Caption,
                Tests = o.Tests.OrderBy(t => t.DisplayOrder).Select(t => new { t.TestCode, t.TestName, t.ProfileId, ProfileName = t.Profile!.Name, t.AssignedAnalyzerId, AssignedAnalyzerName = t.AssignedAnalyzer!.Name, ResultAnalyzerName = t.Result!.Analyzer!.Name }).ToList(),
                TestsTotal = o.Tests.Count, TestsVerified = o.Tests.Count(t => t.Status == OrderTestStatuses.Verified || t.Status == OrderTestStatuses.AutoVerified),
                SamplesCount = o.Samples.Count, HasCritical = o.Tests.Any(t => t.Result != null && (t.Result.Flag == "CRIT_HIGH" || t.Result.Flag == "CRIT_LOW")),
                o.TotalPrice, o.IsAnonymous, o.AnonymousCode,
                HasConfidential = o.IsAnonymous || o.Tests.Any(t => t.Test!.IsConfidential || (t.Profile != null && t.Profile.IsConfidential))
            }).ToListAsync();

        var canReadResults = DtoMapper.CanReadResults(_policy);
        var canConfidential = ConfidentialPolicy.CanRead(_policy);
        // «Реєстр. №» — номери з журналів підрозділів
        var listedIds = items.Select(o => o.Id).ToList();
        var regNumbers = (await _db.JournalEntries.AsNoTracking().Where(j => listedIds.Contains(j.OrderId)).OrderBy(j => j.RegisteredAt).Select(j => new { j.OrderId, j.JournalNumber }).ToListAsync())
            .GroupBy(j => j.OrderId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(j => j.JournalNumber).Distinct()));
        return new PagedResult<OrderListItemDto>
        {
            Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize,
            Items = items.Select(o => new OrderListItemDto
            {
                Id = o.Id, OrderNumber = o.OrderNumber, PatientId = o.PatientId, IsAnonymous = o.IsAnonymous, AnonymousCode = o.AnonymousCode, HasConfidential = o.HasConfidential,
                // FR-GAP-004: анонімний пацієнт для ролей без права — лише код
                PatientName = o.IsAnonymous && !canConfidential ? (string.IsNullOrEmpty(o.AnonymousCode) ? "Анонімно" : $"Анонімно {o.AnonymousCode}") : o.PatientName.Trim(),
                PatientAgeGender = o.IsAnonymous && !canConfidential ? null : DtoMapper.AgeGender(o.Birthday, o.Sex switch { "male" => "M", "female" => "F", _ => "U" }, o.OrderDatetime),
                OrderDatetime = o.OrderDatetime, Status = o.Status, IsUrgentCito = o.IsUrgentCito, DepartmentId = o.DepartmentId, DepartmentName = o.DepartmentName, DoctorName = o.DoctorName,
                Tests = o.Tests.Select(t => new OrderListTestDto { TestCode = t.TestCode, TestName = t.TestName, ServiceName = t.ProfileName ?? t.TestName, AnalyzerName = t.ResultAnalyzerName ?? t.AssignedAnalyzerName }).ToList(),
                ServicesText = string.Join(", ", o.Tests.Select(t => t.ProfileName ?? t.TestName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()),
                AnalyzersText = string.Join(", ", o.Tests.Select(t => t.ResultAnalyzerName ?? t.AssignedAnalyzerName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()),
                RegNumber = regNumbers.GetValueOrDefault(o.Id),
                TestsTotal = o.TestsTotal, TestsVerified = o.TestsVerified, SamplesCount = o.SamplesCount, HasCritical = canReadResults && o.HasCritical, TotalPrice = o.TotalPrice,
                AllowedActions = _policy.AllowedActions(LisEntities.Order, o.Status)
            }).ToList()
        };
    }

    public async Task<OrderDto?> GetByBarcodeAsync(string barcode)
    {
        var orderId = await _db.Samples.AsNoTracking().Where(s => s.Barcode == barcode).Select(s => s.OrderId).FirstOrDefaultAsync();
        return orderId == null ? null : await GetAsync(orderId);
    }

    public async Task<object> TransitionsAsync(string id)
    {
        var order = await LoadLightAsync(id);
        return new
        {
            orderId = order.Id, status = order.Status, roles = _current.LabRoles,
            allowedActions = DtoMapper.OrderAllowedActions(order, _policy),
            samples = order.Samples.Select(s => new { s.Id, s.Barcode, s.Status, allowedActions = _policy.AllowedActions(LisEntities.Sample, s.Status) }),
            tests = order.Tests.Select(t => new { t.Id, t.TestCode, t.Status, allowedActions = _policy.AllowedActions(LisEntities.OrderTest, t.Status) }),
            stateMachine = LisStateMachine.Describe(LisEntities.Order)
        };
    }

    // ------------------------------------------------------------------ create
    public async Task<OrderDto> CreateAsync(CreateOrderRequest req)
    {
        var order = await BuildOrderAsync(req);
        // FR-GAP-055: дублікати призначень у будь-якого платника — попередження (не блокує), факт показу пишеться в аудит
        var duplicates = await DuplicatesAsync(order.PatientId, order.Tests.Select(t => t.TestCode), order.Id, null);
        if (duplicates.Count > 0) _audit.Log("DUPLICATE_WARNING", "lab_order", order.Id, null, duplicates.Select(d => new { d.TestCode, d.OrderNumber }));
        await _db.SaveChangesAsync();
        var dto = await GetAsync(order.Id);
        dto.AnonymousPin = order.IssuedPin; // FR-GAP-004.5: PIN показується один раз
        dto.DuplicateWarnings = duplicates;
        dto.Warnings.AddRange(_planWarnings.Distinct());
        return dto;
    }

    // ------------------------------------------------------------------ FR-GAP-055: дублікати призначень
    /// <summary>Перевірка перед створенням: ті самі тести пацієнту в інших (не скасованих) замовленнях за вікно (доба / тиждень).</summary>
    public async Task<List<DuplicateOrderTestDto>> CheckDuplicatesAsync(DuplicateCheckRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.PatientId)) throw ValidationException.Field("patientId", "Вкажіть пацієнта");
        if (req.WindowHours is < 1 or > 24 * 90) throw ValidationException.Field("windowHours", "Вікно перевірки: 1…2160 год");
        var (tests, _, _) = await _tubes.ResolveAsync(req.ProfileIds, req.TestIds, new HashSet<string>());
        return await DuplicatesAsync(req.PatientId, tests.Select(t => t.Test.Code), req.ExcludeOrderId, req.WindowHours);
    }

    internal async Task<List<DuplicateOrderTestDto>> DuplicatesAsync(string patientId, IEnumerable<string> testCodes, string? excludeOrderId, int? windowHours)
    {
        var codes = testCodes.Distinct().ToList();
        var hours = windowHours ?? await _db.Settings.AsNoTracking().Select(s => s.DuplicateOrderWindowHours).FirstOrDefaultAsync();
        if (codes.Count == 0 || hours <= 0) return new();
        var since = DateTime.UtcNow.AddHours(-hours);
        var rows = await _db.OrderTests.AsNoTracking()
            .Where(t => codes.Contains(t.TestCode) && t.Status != OrderTestStatuses.Rejected && t.Order!.PatientId == patientId && t.OrderId != excludeOrderId
                        && t.Order.RecordState != RecordStates.Deleted && t.Order.Status != OrderStatuses.Cancelled && t.Order.OrderDatetime >= since)
            .Select(t => new { t.TestCode, t.TestName, t.OrderId, t.Order!.OrderNumber, t.Order.OrderDatetime, OrderStatus = t.Order.Status, t.Status, PayerKind = t.Order.Payer == null ? null : t.Order.Payer.Kind })
            .OrderByDescending(t => t.OrderDatetime).ToListAsync();
        return rows.Select(r => new DuplicateOrderTestDto
        {
            TestCode = r.TestCode, TestName = r.TestName, OrderId = r.OrderId, OrderNumber = r.OrderNumber, OrderDatetime = r.OrderDatetime, OrderStatus = r.OrderStatus, TestStatus = r.Status, PayerKind = r.PayerKind,
            Message = $"{RegistrationJournalEngine.TestTitle(r.TestName, r.TestCode)} уже призначено в замовленні №{r.OrderNumber} від {r.OrderDatetime.ToLocalTime():dd.MM.yyyy HH:mm} — можлива повторна оплата"
        }).ToList();
    }

    public async Task<List<OrderDto>> CreateBatchAsync(List<CreateOrderRequest> reqs)
    {
        var ids = new List<string>();
        foreach (var r in reqs) ids.Add((await BuildOrderAsync(r)).Id);
        await _db.SaveChangesAsync();
        var result = new List<OrderDto>();
        foreach (var id in ids) result.Add(await GetAsync(id));
        foreach (var dto in result) dto.AnonymousPin = _db.Orders.Local.FirstOrDefault(o => o.Id == dto.Id)?.IssuedPin;
        return result;
    }

    /// <summary>Код анонімного пацієнта: повторне замовлення (перезабір) зберігає код первинного, нове — отримує наступний.</summary>
    private async Task<string> AnonymousCodeAsync(string? repeatOfOrderId, DateTime at)
    {
        var inherited = repeatOfOrderId == null ? null : await _db.Orders.AsNoTracking().Where(o => o.Id == repeatOfOrderId).Select(o => o.AnonymousCode).FirstOrDefaultAsync();
        return inherited ?? await _numerators.NextAnonymousCodeAsync(at);
    }

    internal async Task<LabOrder> BuildOrderAsync(CreateOrderRequest req, string? repeatOfOrderId = null, BuildOptions? options = null)
    {
        // Пацієнт
        OrdPatient patient;
        if (!string.IsNullOrWhiteSpace(req.PatientId))
            patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == req.PatientId) ?? await _records.ImportPatientAsync(req.PatientId) ?? throw NotFoundException.For("Пацієнт", req.PatientId);
        else if (req.NewPatient != null)
        {
            if (string.IsNullOrWhiteSpace(req.NewPatient.LastName) || string.IsNullOrWhiteSpace(req.NewPatient.FirstName))
                throw ValidationException.Field("newPatient", "Прізвище та ім'я пацієнта обов'язкові");
            req.NewPatient.Gender = NormalizeGender(req.NewPatient.Gender);
            patient = _records.AddPatient(req.NewPatient); // у режимі моста з МІС — 409: пацієнтів веде МІС
            _audit.Log("CREATE", "mis_patient_card", patient.Id, null, req.NewPatient);
        }
        else throw ValidationException.Field("patientId", "Вкажіть patientId або newPatient");

        if (options?.Preselected == null && req.ProfileIds.Count == 0 && req.TestIds.Count == 0)
            throw ValidationException.Field("testIds", "Замовлення має містити хоча б один тест або профіль");

        var at = req.OrderDatetime ?? DateTime.UtcNow;
        var order = new LabOrder
        {
            OrderNumber = await _numerators.NextOrderNumberAsync(at),
            PatientId = patient.Id,
            DoctorId = NullIfEmpty(req.DoctorId),
            DepartmentId = NullIfEmpty(req.DepartmentId) ?? _current.DepartmentId,
            OrderDatetime = at,
            Status = OrderStatuses.New,
            IsUrgentCito = req.IsUrgentCito,
            // FR-GAP-004: анонімне (кодоване) замовлення — пацієнт показується кодом A-{рр}-{00000}
            IsAnonymous = req.IsAnonymous,
            AnonymousCode = req.IsAnonymous ? await AnonymousCodeAsync(repeatOfOrderId, at) : null,

            ClinicalNotes = req.ClinicalNotes,
            IsPregnant = req.IsPregnant,
            PregnancyWeek = req.PregnancyWeek,
            MenstrualPhase = NullIfEmpty(req.MenstrualPhase),
            Icd10Code = NullIfEmpty(req.Icd10Code),
            CreatedById = _current.EmployeeId,
            RepeatOfOrderId = repeatOfOrderId,
            TenantId = _db.CurrentTenantId
        };
        if (order.IsAnonymous)
        {
            // FR-GAP-004.5: одноразовий PIN видачі (6 цифр); у БД — лише хеш
            order.IssuedPin = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            order.AnonymousPinHash = ConfidentialIssueService.PinHash(order.Id, order.IssuedPin);
        }
        await ValidateRefsAsync(order);
        await _referrals.ApplyAsync(order, req, patient);
        options?.Configure?.Invoke(order);
        CitoSla.Apply(order, at); // CITO КДЛ: строк від замовлення до видачі (FR-REG-004)
        _db.Orders.Add(order);

        if (options?.Preselected != null)
        {
            var added = await AddSelectedAsync(order, options.Preselected, options.ItemOf);
            await _routing.RouteAsync(order, added, options.Propose);
        }
        else await _routing.RouteAsync(order, await AddTestsInternalAsync(order, req.ProfileIds, req.TestIds), false);
        await CitoSla.ApplyRulesAsync(_db, order, at); // норматив CITO з довідника (відділення / група досліджень)
        await GeneticsVirologyService.RequireConsentAsync(_db, order.PatientId, order.IsAnonymous, order.Tests.Select(t => t.TestCode)); // FR-TL-033: згода на генетичні дослідження
        await _billing.ApplyPayerAsync(order, req.PayerId, req.PatientInsuranceId, req.AuthorizationNumber);
        await _billing.RecalculateAsync(order);
        // FR-TL-027: кредитний ліміт платника (WARN — попередження у відповіді, BLOCK — 409 CREDIT_LIMIT_EXCEEDED без дозволу)
        var creditWarning = await _billing.CheckCreditLimitAsync(order, req.CreditLimitOverrideReason);
        if (creditWarning != null) _planWarnings.Add(creditWarning);
        if (req.Backdated != null) await ApplyBackdatedAsync(order, req.Backdated);
        await ApplySimplifiedProcessAsync(order);
        OrderConsentService.AddFromRequest(_db, _policy, _audit, _current, order, req.Consents);
        _db.EnqueueRegistration(RegistrationJournalEngine.OrderSource, order.Id, _current); // реєстраційні журнали: номер у тій самій транзакції збереження
        _audit.Log("CREATE", "lab_order", order.Id, null, new { order.OrderNumber, order.PatientId, tests = order.Tests.Select(t => t.TestCode), samples = order.Samples.Select(s => s.Barcode) });
        return order;
    }

    /// <summary>
    /// Реєстрація після простою ЛІС (FR-TL-023): пробірки плану отримують уже наклеєні резервні штрихкоди (з виданого пункту діапазону),
    /// статус «взято» з фактичним часом забору; замовлення позначається «введено заднім числом» (аудит BACKDATED_ENTRY).
    /// </summary>
    private async Task ApplyBackdatedAsync(LabOrder order, BackdatedEntryRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.DowntimeBackdatedEntry));
        var now = DateTime.UtcNow;
        var collectedAt = req.CollectedAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(req.CollectedAt, DateTimeKind.Utc) : req.CollectedAt.ToUniversalTime();
        if (collectedAt > now.AddMinutes(5)) throw ValidationException.Field("backdated.collectedAt", "Фактичний час забору не може бути в майбутньому");
        if (collectedAt < now.AddDays(-30)) throw ValidationException.Field("backdated.collectedAt", "Введення заднім числом — не більше 30 діб після забору");
        var barcodes = req.ReserveBarcodes.Select(b => (b ?? "").Trim()).ToList();
        var samples = order.Samples.Where(s => s.Status == SampleStatuses.Pending).OrderBy(s => s.GroupNumb).ToList();
        if (barcodes.Count != samples.Count)
            throw ValidationException.Field("backdated.reserveBarcodes", $"План пробірок: {samples.Count}, резервних штрихкодів: {barcodes.Count} — відскануйте штрихкод кожної взятої пробірки");
        if (barcodes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != barcodes.Count) throw ValidationException.Field("backdated.reserveBarcodes", "Резервні штрихкоди повторюються");
        for (var i = 0; i < samples.Count; i++)
        {
            var range = await ReserveBarcodePool.ResolveAsync(_db, barcodes[i]);
            if (order.DepartmentId != null && range.DivisionId != order.DepartmentId)
                throw new ConflictException($"Штрихкод {barcodes[i]} видано іншому пункту забору") { Code = "RESERVE_BARCODE_OTHER_POINT" };
            var s = samples[i];
            s.Barcode = barcodes[i];
            s.IsReserveBarcode = true;
            s.Status = SampleStatuses.Collected;
            s.CollectedAt = collectedAt;
            s.CollectedById = _current.EmployeeId;
            s.CollectionPointId = range.DivisionId;
        }
        if (order.OrderDatetime > collectedAt) order.OrderDatetime = collectedAt;
        order.IsBackdated = true;
        order.BackdatedReason = string.IsNullOrWhiteSpace(req.Reason) ? "Введено після простою ЛІС" : req.Reason.Trim();
        _state.RecomputeFromSamples(order);
        _audit.Log("BACKDATED_ENTRY", "lab_order", order.Id, null, new { collectedAt, enteredAt = now, barcodes, order.BackdatedReason });
    }

    private async Task ApplySimplifiedProcessAsync(LabOrder order)
    {
        if (order.Status != OrderStatuses.New) return;
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync();
        if (settings is not { SimplifiedProcess: true }) return;
        var now = DateTime.UtcNow;
        foreach (var sample in order.Samples.Where(s => s.Status == SampleStatuses.Pending))
        {
            sample.Status = SampleStatuses.Received;
            sample.CollectedAt ??= order.OrderDatetime;
            sample.CollectedById ??= _current.EmployeeId;
            sample.ReceivedAt = now;
            sample.ReceivedById = _current.EmployeeId;
        }
        order.Status = OrderStatuses.Received;
        _state.EmitCollectedForOrder(order);
    }

    private async Task ValidateRefsAsync(LabOrder order)
    {
        if (order.DoctorId != null && !await _db.Employees.AnyAsync(e => e.Id == order.DoctorId)) throw ValidationException.Field("doctorId", "Лікаря не знайдено");
        if (order.DepartmentId != null && !await _db.Divisions.AnyAsync(d => d.Id == order.DepartmentId)) throw ValidationException.Field("departmentId", "Підрозділ не знайдено");
    }

    /// <summary>Додає тести/профілі до замовлення з плануванням пробірок за правилами тари (FR-PRE-004).</summary>
    private async Task<List<LabOrderTest>> AddTestsInternalAsync(LabOrder order, List<string> profileIds, List<string> testIds)
    {
        var existingCodes = new HashSet<string>(order.Tests.Select(t => t.TestCode));
        var (toAdd, profiles, singles) = await _tubes.ResolveAsync(profileIds, testIds, existingCodes);
        foreach (var p in profiles) order.TotalPrice += p.Price;
        foreach (var t in singles.Where(t => toAdd.Any(a => a.Test.Id == t.Id && a.Profile == null))) order.TotalPrice += t.Price;
        if (toAdd.Count == 0 && order.Tests.Count == 0) throw new ValidationException("Немає нових тестів для додавання");

        return await AddSelectedAsync(order, toAdd, null);
    }

    internal async Task<List<LabOrderTest>> AddSelectedAsync(LabOrder order, List<SelectedTest> toAdd, Func<SelectedTest, string?>? itemOf)
    {
        var created = new List<LabOrderTest>();
        if (toAdd.Count == 0) return created;
        var plan = await _tubes.BuildAsync(toAdd, order);
        _planWarnings.AddRange(plan.Warnings);
        // FR-PRE-001: пункт забору, обраний при реєстрації (підрозділ виду COLLECTION_POINT), фіксується в пробі
        var collectionPointId = order.DepartmentId == null ? null
            : await _db.Divisions.AsNoTracking().Where(d => d.Id == order.DepartmentId && d.Type == DivisionTypes.CollectionPoint).Select(d => d.Id).FirstOrDefaultAsync();
        var sampleByTest = new Dictionary<string, string>();
        foreach (var tube in plan.Tubes.Where(t => t.NewTests.Count > 0))
        {
            var sample = tube.ExistingSampleId == null ? null : order.Samples.First(s => s.Id == tube.ExistingSampleId);
            if (sample == null)
            {
                sample = new LabOrderSample
                {
                    OrderId = order.Id, Barcode = await _numerators.NextSampleBarcodeAsync(order), TubeTypeId = tube.TubeTypeId, BiomaterialTypeId = tube.BiomaterialTypeId,
                    GroupNumb = order.Samples.Count + 1, Status = SampleStatuses.Pending, CollectionPointId = collectionPointId,
                    PlanReasons = tube.Reasons.Count == 0 ? null : string.Join(",", tube.Reasons)
                };
                order.Samples.Add(sample);
            }
            foreach (var t in tube.NewTests) sampleByTest[t.TestId] = sample.Id;
        }

        var displayOrder = order.Tests.Count == 0 ? 0 : order.Tests.Max(t => t.DisplayOrder);
        var calendar = await ReadyDatePlanner.LoadContextAsync(_db);
        foreach (var sel in toAdd)
        {
            var test = _db.Entry(sel.Test).State == EntityState.Detached ? await _db.Tests.FindAsync(sel.Test.Id) ?? sel.Test : sel.Test;
            var t = new LabOrderTest
            {
                OrderId = order.Id, SampleId = sampleByTest[sel.Test.Id], ProfileId = sel.Profile?.Id, TestId = sel.Test.Id, TestCode = sel.Test.Code, TestName = sel.Test.Name,
                Status = OrderTestStatuses.Pending, DisplayOrder = ++displayOrder, Test = test, PerformerId = sel.PerformerId, OrderItemId = itemOf?.Invoke(sel)
            };
            order.Tests.Add(t);
            created.Add(t);
            await ReadyDatePlanner.RecomputeAsync(_db, t, order, null, calendar); // FR-TND-022
        }
        return created;
    }

    internal async Task<List<LabOrderTest>> AddPreselectedAsync(LabOrder order, List<(LabTestDefinition Test, LabTestProfile? Profile)> pairs, Func<SelectedTest, string?> itemOf, bool propose)
    {
        var selected = await _tubes.SelectAsync(pairs, new HashSet<string>(order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).Select(t => t.TestCode)));
        var added = await AddSelectedAsync(order, selected, itemOf);
        await _routing.RouteAsync(order, added, propose);
        await _billing.RecalculateAsync(order);
        if (added.Count > 0) _state.RecomputeReopen(order);
        return added;
    }

    // ------------------------------------------------------------------ edit
    public async Task<OrderDto> UpdateAsync(string id, UpdateOrderRequest req)
    {
        var order = await LoadAsync(id);
        _policy.Ensure(LisEntities.Order, OrderActions.Edit, order.Status, $"Замовлення {order.OrderNumber}");
        var before = new { order.DoctorId, order.DepartmentId, order.IsUrgentCito, order.ClinicalNotes, order.IsPregnant, order.PregnancyWeek, order.MenstrualPhase, order.Icd10Code, order.EhealthReferralId };
        if (req.DoctorId != null) order.DoctorId = NullIfEmpty(req.DoctorId);
        if (req.DepartmentId != null) order.DepartmentId = NullIfEmpty(req.DepartmentId);
        if (req.IsUrgentCito.HasValue)
        {
            var hadDue = order.SlaDueAt != null;
            var markedAt = DateTime.UtcNow;
            order.IsUrgentCito = req.IsUrgentCito.Value; CitoSla.Apply(order, markedAt);
            if (!hadDue && order.SlaDueAt != null) await CitoSla.ApplyRulesAsync(_db, order, markedAt);
        }
        if (req.EhealthReferralId != null && NullIfEmpty(req.EhealthReferralId) != order.EhealthReferralId)
            throw new ConflictException("Е-направлення змінюється лише перереєстрацією замовлення (скасуйте замовлення — направлення буде звільнено)");
        if (req.ClinicalNotes != null) order.ClinicalNotes = req.ClinicalNotes;
        if (req.IsPregnant.HasValue) order.IsPregnant = req.IsPregnant.Value;
        if (req.PregnancyWeek.HasValue) order.PregnancyWeek = req.PregnancyWeek;
        if (req.MenstrualPhase != null) order.MenstrualPhase = NullIfEmpty(req.MenstrualPhase);
        if (req.Icd10Code != null) order.Icd10Code = NullIfEmpty(req.Icd10Code);
        await ValidateRefsAsync(order);
        _audit.Log("UPDATE", "lab_order", order.Id, before, req);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<OrderDto> AddTestsAsync(string id, AddTestsRequest req)
    {
        var order = await LoadAsync(id);
        _policy.Ensure(LisEntities.Order, OrderActions.AddTest, order.Status, $"Замовлення {order.OrderNumber}");
        var beforeCodes = order.Tests.Select(t => t.TestCode).ToList();
        var added = await AddTestsInternalAsync(order, req.ProfileIds, req.TestIds);
        await _routing.RouteAsync(order, added, false);
        await _billing.RecalculateAsync(order);
        _state.RecomputeReopen(order);
        _audit.Log("ADD_TESTS", "lab_order", order.Id, beforeCodes, order.Tests.Select(t => t.TestCode));
        // FR-GAP-054: дозамовлення на взяту пробірку — у якій пробірці виконується кожен доданий тест і чи потрібен новий забір (аудит ADD_ON)
        var collected = order.Samples.Where(s => s.CollectedAt != null).Select(s => s.Id).ToHashSet();
        if (collected.Count > 0)
            _audit.Log("ADD_ON", "lab_order", order.Id, null, new
            {
                tests = added.Select(t => new { t.TestCode, barcode = order.Samples.First(s => s.Id == t.SampleId).Barcode, inCollectedSample = collected.Contains(t.SampleId!) }),
                warnings = _planWarnings.Distinct()
            });
        var duplicates = await DuplicatesAsync(order.PatientId, added.Select(t => t.TestCode), order.Id, null);
        await _db.SaveChangesAsync();
        var dto = await GetAsync(id);
        dto.Warnings.AddRange(_planWarnings.Distinct());
        dto.DuplicateWarnings = duplicates;
        return dto;
    }

    public async Task<OrderDto> RemoveTestAsync(string orderId, string orderTestId)
    {
        var order = await LoadAsync(orderId);
        var test = order.Tests.FirstOrDefault(t => t.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        _policy.Ensure(LisEntities.Order, OrderActions.RemoveTest, order.Status, $"Замовлення {order.OrderNumber}");
        _policy.Ensure(LisEntities.OrderTest, TestActions.Remove, test.Status, $"Тест «{RegistrationJournalEngine.TestTitle(test.TestName, test.TestCode)}»");
        order.Tests.Remove(test);
        _db.OrderTests.Remove(test);
        if (test.ProfileId == null) order.TotalPrice -= test.Test?.Price ?? 0;
        if (order.TotalPrice < 0) order.TotalPrice = 0;
        // Порожня неузята пробірка — прибрати
        var sample = order.Samples.FirstOrDefault(s => s.Id == test.SampleId);
        if (sample != null && sample.Status == SampleStatuses.Pending && !order.Tests.Any(t => t.SampleId == sample.Id))
        {
            order.Samples.Remove(sample);
            _db.Samples.Remove(sample);
        }
        if (order.Tests.Count == 0) throw new ConflictException("Неможливо видалити останній тест замовлення — скасуйте замовлення");
        await _billing.RecalculateAsync(order);
        _audit.Log("REMOVE_TEST", "lab_order", order.Id, new { test.TestCode }, null);
        await _db.SaveChangesAsync();
        return await GetAsync(orderId);
    }

    public async Task<OrderDto> AddSampleAsync(string id, AddSampleRequest req)
    {
        var order = await LoadAsync(id);
        _policy.Ensure(LisEntities.Order, OrderActions.AddSample, order.Status, $"Замовлення {order.OrderNumber}");
        if (!await _db.TubeTypes.AnyAsync(t => t.Id == req.TubeTypeId)) throw ValidationException.Field("tubeTypeId", "Тип пробірки не знайдено");
        if (!await _db.BiomaterialTypes.AnyAsync(b => b.Id == req.BiomaterialTypeId)) throw ValidationException.Field("biomaterialTypeId", "Біоматеріал не знайдено");
        var sample = new LabOrderSample
        {
            OrderId = order.Id, Barcode = await _numerators.NextSampleBarcodeAsync(order), TubeTypeId = req.TubeTypeId, BiomaterialTypeId = req.BiomaterialTypeId,
            GroupNumb = order.Samples.Count + 1, Status = SampleStatuses.Pending
        };
        order.Samples.Add(sample);
        foreach (var tid in req.OrderTestIds)
        {
            var t = order.Tests.FirstOrDefault(x => x.Id == tid) ?? throw NotFoundException.For("Тест замовлення", tid);
            if (t.Status != OrderTestStatuses.Pending) throw new ConflictException($"Тест «{RegistrationJournalEngine.TestTitle(t.TestName, t.TestCode)}» вже в роботі — перенести на іншу пробірку неможливо");
            t.SampleId = sample.Id;
        }
        _audit.Log("ADD_SAMPLE", "lab_order_sample", sample.Id, null, new { sample.Barcode, order.OrderNumber });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    // ------------------------------------------------------------------ transitions
    public async Task<OrderDto> CancelAsync(string id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину скасування");
        var (reasonCode, reasonText) = await ReasonCatalog.ResolveCancelAsync(_db, reason);
        reason = reasonText;
        var order = await LoadAsync(id);
        var rule = _policy.Ensure(LisEntities.Order, OrderActions.Cancel, order.Status, $"Замовлення {order.OrderNumber}");
        var before = order.Status;
        order.Status = rule.ToStatus!;
        order.CancelReason = reason;
        order.CancelReasonCode = reasonCode;
        await _referrals.ReleaseAsync(order, reason);
        foreach (var t in order.Tests.Where(t => !OrderTestStatuses.Final.Contains(t.Status))) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = "Замовлення скасовано: " + reason; }
        foreach (var s in order.Samples.Where(s => s.Status == SampleStatuses.Pending || s.Status == SampleStatuses.Collected)) { s.Status = SampleStatuses.Rejected; s.RejectReason = "Замовлення скасовано"; }
        // Позиції у відкритих реєстрах зовнішніх лабораторій — відкликати
        var testIds = order.Tests.Select(t => t.Id).ToList();
        foreach (var item in await _db.SendOutItems.Where(i => testIds.Contains(i.OrderTestId) && SendOutItemStatuses.Open.Contains(i.Status)).ToListAsync())
        { item.Status = SendOutItemStatuses.Recalled; item.RejectReason = "Замовлення скасовано: " + reason; }
        // Перерахунок вартості: скасовані позиції не тарифікуються; сплачене пацієнтом стає сумою до повернення
        await _billing.RecalculateAsync(order);
        _audit.Log("CANCEL", "lab_order", order.Id, new { status = before }, new { status = order.Status, reason });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<OrderDto> RejectAsync(string id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину відхилення");
        var (reasonCode, reasonText) = await ReasonCatalog.ResolveCancelAsync(_db, reason);
        reason = reasonText;
        var order = await LoadAsync(id);
        var rule = _policy.Ensure(LisEntities.Order, OrderActions.Reject, order.Status, $"Замовлення {order.OrderNumber}");
        var before = order.Status;
        order.Status = rule.ToStatus!;
        order.CancelReason = reason;
        order.CancelReasonCode = reasonCode;
        foreach (var t in order.Tests.Where(t => !OrderTestStatuses.Final.Contains(t.Status))) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = reason; }
        _audit.Log("REJECT", "lab_order", order.Id, new { status = before }, new { status = order.Status, reason });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task DeleteAsync(string id)
    {
        var order = await LoadAsync(id);
        _policy.Ensure(LisEntities.Order, OrderActions.Delete, order.Status, $"Замовлення {order.OrderNumber}");
        _db.Orders.Remove(order); // каскад: проби, тести
        _audit.Log("DELETE", "lab_order", order.Id, new { order.OrderNumber, order.Status }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<OrderDto> ReopenAsync(string id, string? comment)
    {
        var order = await LoadAsync(id);
        var rule = _policy.Ensure(LisEntities.Order, OrderActions.Reopen, order.Status, $"Замовлення {order.OrderNumber}");
        if (string.IsNullOrWhiteSpace(comment)) throw ValidationException.Field("reason", "Вкажіть причину повернення замовлення в роботу");
        var before = order.Status;
        order.Status = rule.ToStatus!;
        order.CompletedAt = null;
        order.ReleasedAt = null;
        order.VerifyToken = null;
        ResultPublicationService.ResetOnReopen(order);
        _audit.Log("REOPEN", "lab_order", order.Id, new { status = before }, new { status = order.Status }, comment);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>Видача: усі тести VERIFIED/AUTO_VERIFIED → RELEASED, mis_diagnostic_report (FINAL), сповіщення пацієнта (QUEUED).</summary>
    public async Task<OrderDto> ReleaseAsync(string id)
    {
        var order = await LoadAsync(id);
        // Якщо всі тести вже верифіковано, а статус ще IN_PROGRESS — довершуємо автоматично
        _state.RecomputeCompletion(order);
        var rule = _policy.Ensure(LisEntities.Order, OrderActions.Release, order.Status, $"Замовлення {order.OrderNumber}");
        var pending = order.Tests.Where(t => !OrderTestStatuses.Final.Contains(t.Status)).Select(t => RegistrationJournalEngine.TestTitle(t.TestName, t.TestCode)).ToList();
        if (pending.Count > 0) throw new ConflictException($"Видача неможлива: не верифіковано тести {string.Join(", ", pending)}");
        if (!order.Tests.Any(t => OrderTestStatuses.VerifiedAny.Contains(t.Status))) throw new ConflictException("Видача неможлива: у замовленні немає верифікованих результатів");

        var now = DateTime.UtcNow;
        order.Status = rule.ToStatus!;
        order.ReleasedAt = now;
        order.ReleasedById = _current.EmployeeId;
        order.VerifyToken = _state.VerifyToken(order.Id, now);

        var performer = order.Tests.Select(t => t.Result?.VerifiedById).FirstOrDefault(v => v != null) ?? _current.EmployeeId;
        // [MedLink] mis_diagnostic_report: висновок за замовленням (передача в ЕСОЗ — R2). Код послуги — з каталогу eHealth профілю або е-направлення.
        var critical = order.Tests.Count(t => t.Result != null && Core.Clinical.ResultFlags.IsCritical(t.Result.Flag));
        var referral = order.EhealthReferralId == null ? null : await _db.Referrals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == order.EhealthReferralId);
        var ehealthServiceId = order.Tests.Select(t => t.Profile?.EhealthServiceCatalogServiceId).FirstOrDefault(x => x != null)
                               ?? referral?.ServiceCatalogServiceId
                               ?? await _db.ServiceCatalog.AsNoTracking().Where(s => s.Code == MedLinkDefaults.GenericLabServiceCode).Select(s => s.Id).SingleOrDefaultAsync()
                               ?? throw new InvalidOperationException($"Послугу каталогу {MedLinkDefaults.GenericLabServiceCode} не знайдено");
        var performerName = (await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == performer))?.Caption;
        var report = new MisDiagnosticReport
        {
            RegNumber = order.OrderNumber, RegDate = now, Caption = string.Join("; ", order.Tests.Select(t => t.Profile?.Name ?? t.TestName).Distinct()),
            Status = 0, PatientCardId = order.PatientId, TenantId = order.TenantId,
            LegalEntityId = order.TenantId, DivisionId = order.DepartmentId ?? throw new InvalidOperationException($"Замовлення {order.OrderNumber}: підрозділ не задано"), DocumentTypeId = await _db.EnumRecordIdAsync("MedicalDocumentType", "DiagnosticReport"),
            EhealthServiceCatalogServiceId = ehealthServiceId, EhealthIncomingMedicalReferralId = order.EhealthReferralId,
            EffectiveDateTimeStart = order.Samples.Min(s => s.CollectedAt) ?? order.OrderDatetime, EffectiveDateTimeEnd = now, IssuedAt = now,
            PerformerString = performerName, IsPerformerString = true, IsPrimarySource = true,
            Description = $"Лабораторне дослідження №{order.OrderNumber}: {order.Tests.Count} показників, критичних: {critical}"
        };
        _db.DiagnosticReports.Add(report);
        order.DiagnosticReportId = report.Id;
        await _referrals.CompleteAsync(order, report, now);
        foreach (var item in order.Items.Where(i => i.Status == "ACTIVE")) { item.Status = "DONE"; MisReferralService.EmitFor(_db, order, MisEvents.ResultReady, new { item.InterventionCode, diagnosticReportId = order.DiagnosticReportId }); }
        MisReferralService.EmitFor(_db, order, MisEvents.Completed, new { order.OrderNumber, diagnosticReportId = order.DiagnosticReportId });

        var published = await _publication.OnReleasedAsync(order, now);
        _audit.Log("RELEASE", "lab_order", order.Id, new { status = OrderStatuses.Completed }, new { status = order.Status, order.ReleasedAt, order.VerifyToken, publishedToPatient = published });
        await _db.SaveChangesAsync();
        await ArchiveIssuedReportAsync(order.Id);
        return await GetAsync(id);
    }

    /// <summary>
    /// Бланк фіксується в архіві в момент видачі: перша видача — версія 1 (ISSUED), повторна після повернення в роботу — наступна версія (AMENDED).
    /// Збій архівації не скасовує видачу (запис у журналі), бланк можна заархівувати вручну.
    /// </summary>
    private async Task ArchiveIssuedReportAsync(string orderId)
    {
        try
        {
            var host = _services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Host.Value;
            await _services.GetRequiredService<ReportService>().ArchiveAsync(orderId, host);
        }
        catch (Exception ex)
        {
            _services.GetService<ILogger<OrderService>>()?.LogWarning(ex, "Report archiving failed for order {OrderId}", orderId);
        }
    }

    public async Task<object?> VerifyByTokenAsync(string token)
    {
        var tenantId = await _db.RunAsVerifyTokenAsync(token, () => _db.Orders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.VerifyToken == token && o.Status == OrderStatuses.Released).Select(o => o.TenantId).FirstOrDefaultAsync());
        if (tenantId == null) return null;
        return await _db.RunAsTenantAsync<object?>(tenantId, async () =>
        {
            var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.VerifyToken == token && o.Status == OrderStatuses.Released);
            if (order == null) return null;
            var lab = await _db.LabSettingsAsync();
            return new { orderNumber = order.OrderNumber, releasedAt = order.ReleasedAt, lab = lab?.Name, valid = true };
        });
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static string NormalizeGender(string? g) => (g ?? "").Trim().ToUpperInvariant() switch
    {
        "M" or "MALE" or "Ч" or "ЧОЛ" => "M",
        "F" or "FEMALE" or "Ж" or "ЖІН" => "F",
        _ => "U"
    };
}

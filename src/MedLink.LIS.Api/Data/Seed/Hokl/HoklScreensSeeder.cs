// =============================================================================
// Наповнення екранів роликів ХОКЛ, які на стенді були порожні (F3): документи, робочі штативи, логістика й маршрути кур'єра, електронна черга,
// інтеграції, допуски персоналу, технологічні карти, пошта направлень, економіка тесту, журнал відділення, а також (HoklScreensSeeder.Workflows.cs)
// цитологія, погодження страхової, планшетні серії ПЛР/ІФА, зовнішні лабораторії, вхідні направлення МІС.
// Кожен блок — окремий маркер hokl.f3.* (ідемпотентно, незалежно від інших), працює на вже наповненій базі стенду: нічого не видаляє, використовує
// наявні замовлення й проби історії ХОКЛ. Блоки, що залежать від поточної дати (черга, журнал відділення за сьогодні), мають маркер на добу й
// повторюються перед записом (PrepareDayAsync). Усі назви й особи вигадані.
// =============================================================================
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed partial class HoklScreensSeeder
{
    public const string MarkerPrefix = "hokl.f3.";

    private readonly LisDbContext _db;
    private readonly IServiceProvider _services;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;
    private readonly ILogger<HoklScreensSeeder> _log;
    private Dictionary<string, string> _div = new();

    /// <summary>Помилки кроків останнього запуску (для діагностики й тестів).</summary>
    public List<string> Failures { get; } = new();

    public HoklScreensSeeder(LisDbContext db, IServiceProvider services, ICurrentEmployee current, INumeratorService numerators, ILogger<HoklScreensSeeder> log)
    {
        _db = db; _services = services; _current = current; _numerators = numerators; _log = log;
    }

    private static string Id(string key) => DeterministicGuid.For("hokl:f3:" + key);
    private static string Emp(string key) => HoklDemoSeeder.EmployeeId(key);
    private string Div(string code) => _div.GetValueOrDefault(code) ?? throw new InvalidOperationException("Підрозділ " + code + " не знайдено");

    private async Task ActAsAsync(string key = "admin")
    {
        var e = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == Emp(key));
        if (e == null) return;
        _current.Set(e, e.Id, "seed");
        _db.CurrentUserId = e.Id;
    }

    private async Task<bool> MarkedAsync(string name) => await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(MarkerPrefix + name));

    private async Task MarkAsync(string name, string note)
    {
        _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(MarkerPrefix + name), Note = note, AppliedOn = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    /// <summary>Видаляє всі маркери F3 (скидання історії ХОКЛ): блоки, що спиралися на замовлення, наповнюються заново.</summary>
    public static Task ClearMarkersAsync(LisDbContext db)
    {
        // код маркера — детермінований GUID (на PostgreSQL це uuid, StartsWith неможливий): статичні блоки — за кодом, добові (черга, журнал) — за приміткою
        var codes = new[] { "documents", "competency", "routemaps", "integrations", "mail", "cost", "racks", "logistics", "performers", "cyto", "finance", "plate", "sendout", "mis", "schedules" }
            .Select(n => SeedService.MarkerCode(MarkerPrefix + n)).ToList();
        return db.SeedMarkers.Where(m => codes.Contains(m.Code) || (m.Note != null && (m.Note.StartsWith("Електронна черга") || m.Note.StartsWith("Журнал відділення")))).ExecuteDeleteAsync();
    }

    private async Task StepAsync(string name, string note, Func<Task<int>> action)
    {
        // точка збереження: на PostgreSQL помилка всередині транзакції блокує всі наступні команди, тож збій кроку відкочується лише до його початку
        await using var tx = await _db.BeginNestedAsync();
        try
        {
            await ActAsAsync();
            if (await MarkedAsync(name)) return;
            var n = await action();
            await ActAsAsync();
            await MarkAsync(name, $"{note}: {n}");
            await tx.CommitAsync();
            _log.LogInformation("ХОКЛ F3: {Note} — {N}", note, n);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "ХОКЛ F3: крок «{Note}» не виконано", note); Failures.Add(name + ": " + ex.GetType().Name + ": " + ex.Message);
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
        }
    }

    /// <summary>Усі блоки з одноразовими маркерами (порядок: довідники й документи → дані, що спираються на замовлення → сервісні сценарії).</summary>
    public async Task RunAsync()
    {
        _div = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        await StepAsync("documents", "Документи лабораторії", SeedDocumentsAsync);
        await StepAsync("competency", "Допуски персоналу", SeedCompetenciesAsync);
        await StepAsync("routemaps", "Технологічні карти", SeedRouteMapsAsync);
        await StepAsync("integrations", "Інтеграції", SeedIntegrationsAsync);
        await StepAsync("mail", "Пошта направлень", SeedMailAsync);
        await StepAsync("cost", "Норми витрат і списання", SeedCostAsync);
        await StepAsync("racks", "Робочі штативи", SeedRacksAsync);
        await StepAsync("logistics", "Маршрути кур'єра й маніфести", SeedLogisticsAsync);
        await StepAsync("performers", "Зовнішні лабораторії (довідник)", SeedPerformersAsync);
        await StepAsync("cyto", "Цитологія", SeedCytologyAsync);
        await StepAsync("finance", "Погодження страхової", SeedFinanceAsync);
        await StepAsync("plate", "Планшетні серії ПЛР/ІФА", SeedPlateAsync);
        await StepAsync("sendout", "Зовнішні лабораторії (реєстри)", SeedSendOutsAsync);
        await StepAsync("mis", "Вхідні направлення МІС", SeedMisReferralsAsync);
        await PrepareStandAsync(live: false); // дані S2 (архів, акти, схожа картка, прилад без зв'язку) — лише в prepare, не під час стартового засіву
    }

    /// <summary>Блоки, що залежать від поточної дати: електронна черга й журнал відділення за сьогодні. Маркер — на добу.</summary>
    public async Task PrepareDayAsync()
    {
        _div = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        var day = DateTime.UtcNow.ToLab(LabClock.Zone(null)).ToString("yyyy-MM-dd");
        await StepAsync("queue:" + day, "Електронна черга", SeedQueueAsync);
        await StepAsync("journal:" + day, "Журнал відділення", SeedJournalAsync);
    }

    private static DateTime LocalToUtc(DateTime local)
    {
        var tz = LabClock.Zone(null);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    // ------------------------------------------------------------------ документи лабораторії

    private static DocModel Doc(string title, params (string Kind, string Text)[] blocks)
    {
        var m = new DocModel();
        m.Blocks.Add(new DocBlock { Kind = "h1", Runs = { new DocRun { Text = title, Bold = true } } });
        foreach (var (kind, text) in blocks) m.Blocks.Add(new DocBlock { Kind = kind, Runs = { new DocRun { Text = text } } });
        return m;
    }


    private async Task<int> SeedDocumentsAsync()
    {
        var specs = new (string Key, string Name, string Category, string Description, DocModel Model)[]
        {
            ("sop-collect", "СОП-01 Забір венозної крові", "SOP", "Порядок забору, маркування й передачі пробірок", Doc("СОП-01. Забір венозної крові",
                ("h2", "1. Підготовка"), ("p", "Перевірте особу пацієнта за двома ідентифікаторами, зіставте дані з направленням, підготуйте тару за переліком досліджень."),
                ("h2", "2. Забір"), ("li", "Накладіть джгут не довше ніж на одну хвилину."), ("li", "Дотримуйтесь порядку заповнення пробірок: гемокультура, цитрат, сироватка, гепарин, ЕДТА, глюкоза."), ("li", "Обережно перемішайте пробірки, не струшуйте."),
                ("h2", "3. Маркування й передача"), ("p", "Наклейте штрихкод у присутності пацієнта, зафіксуйте час забору й передайте пробірки у лабораторію у контейнері."))),
            ("sop-transport", "СОП-02 Транспортування біоматеріалу", "SOP", "Температурні режими, контейнери, маршрутні листи", Doc("СОП-02. Транспортування біоматеріалу",
                ("p", "Пробірки транспортуються у герметичних контейнерах за маршрутним листом."),
                ("h2", "Температурні режими"), ("li", "Сироватка, плазма: +2…+8 °C, до 4 годин."), ("li", "Цільна кров (ЕДТА): +15…+25 °C, до 6 годин."), ("li", "Матеріал для посіву: +15…+25 °C, до 2 годин."),
                ("p", "Порушення температурного режиму фіксується у маршрутному листі, проба передається на розгляд лікарю-лаборанту."))),
            ("sop-critical", "СОП-03 Критичні значення і повідомлення лікаря", "SOP", "Перелік критичних значень, строки й порядок повідомлення", Doc("СОП-03. Критичні значення",
                ("p", "Критичне значення повідомляється відповідальному лікарю відділення телефоном у межах 15 хвилин після верифікації."),
                ("li", "Назвіть пацієнта, показник, значення й час отримання."), ("li", "Отримайте зворотне повторення значення."), ("li", "Зафіксуйте повідомлення у журналі дзвінків ЛІС."),
                ("p", "За відсутності відповіді повідомляється завідувач лабораторії за ланцюгом ескалації."))),
            ("sop-downtime", "СОП-07 Робота при недоступності ЛІС", "SOP", "Паперові бланки й порядок відновлення даних", Doc("СОП-07. Робота при недоступності ЛІС",
                ("p", "У разі недоступності ЛІС направлення оформлюються на паперових бланках, номери проб призначаються з резервного діапазону."),
                ("li", "Результати записуються у журнал на паперовому носії."), ("li", "Після відновлення роботи дані вносяться до ЛІС протягом зміни, паперові бланки зберігаються."))),
            ("tpl-referral", "Шаблон направлення на лабораторне дослідження", "TEMPLATE", "Бланк направлення для відділень", Doc("Направлення на лабораторне дослідження",
                ("p", "Відділення: ____________  Лікар: ____________"), ("p", "Пацієнт: ____________  Дата народження: ____________"), ("p", "Діагноз (МКХ-10): ________  Терміновість: звичайна / CITO"), ("p", "Перелік досліджень: ____________________________"))),
            ("tpl-reject", "Акт відхилення проби", "ACT", "Форма акта про відхилення біоматеріалу", Doc("Акт відхилення проби",
                ("p", "Штрихкод проби: ____________  Направлення №: ____________"), ("p", "Причина відхилення: гемоліз / згусток / недостатній об'єм / невідповідна тара / порушення температури"),
                ("p", "Повідомлено відділення: ____________ Час: ________  Відповідальний: ____________"))),
            ("act-handover", "Акт приймання-передачі результатів", "ACT", "Передача бланків клінікам-замовникам", Doc("Акт приймання-передачі результатів",
                ("p", "Лабораторія передала, а представник замовника прийняв бланки результатів за переліком направлень."), ("p", "Кількість бланків: ____  Підпис лабораторії: ________  Підпис представника: ________")))
        };
        var admin = Emp("admin");
        var added = 0;
        foreach (var s in specs)
        {
            var id = Id("doc:" + s.Key);
            if (await _db.Documents.AnyAsync(d => d.Id == id)) continue;
            var bytes = DocumentCodecs.WriteDocx(s.Model);
            _db.Documents.Add(new LabDocument { Id = id, Name = s.Name, Kind = "DOCX", Category = s.Category, Description = s.Description, OwnerId = admin, CurrentVersion = 1 });
            _db.DocumentVersions.Add(Version(id, 1, bytes, "Створено", admin));
            added++;
        }
        // таблиця з графіком калібрувань (XLSX) з двома версіями
        var xid = Id("doc:calibration-plan");
        if (!await _db.Documents.AnyAsync(d => d.Id == xid))
        {
            var sheet = new SheetModel { Name = "Калібрування" };
            sheet.Rows.Add(new List<string> { "Прилад", "Показник", "Остання дата", "Наступна дата", "Відповідальний" });
            var today = DateTime.UtcNow.Date;
            foreach (var (a, t, ago) in new[] { ("cobas pure c 303", "Глюкоза, креатинін", 12), ("cobas pure e 402", "ТТГ, тропонін", 20), ("Sysmex XN", "Загальний аналіз крові", 6), ("Sysmex CA", "ПЧ, АЧТЧ", 9), ("ABL800 Flex", "pH, газові показники", 3) })
                sheet.Rows.Add(new List<string> { a, t, today.AddDays(-ago).ToString("dd.MM.yyyy"), today.AddDays(30 - ago).ToString("dd.MM.yyyy"), "Бойко Н. І." });
            var v1 = DocumentCodecs.WriteXlsx(new[] { sheet });
            _db.Documents.Add(new LabDocument { Id = xid, Name = "Графік калібрувань приладів", Kind = "XLSX", Category = "OTHER", Description = "Планові калібрування на місяць", OwnerId = admin, CurrentVersion = 2 });
            _db.DocumentVersions.Add(Version(xid, 1, v1, "Створено", admin));
            sheet.Rows.Add(new List<string> { "Radiometer ABL800 (ВАІТ)", "pH, газові показники", today.AddDays(-2).ToString("dd.MM.yyyy"), today.AddDays(28).ToString("dd.MM.yyyy"), "Бойко Н. І." });
            _db.DocumentVersions.Add(Version(xid, 2, DocumentCodecs.WriteXlsx(new[] { sheet }), "Додано другий ВАІТ-аналізатор", admin));
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    private static LabDocumentVersion Version(string docId, int no, byte[] bytes, string comment, string by) => new()
    {
        DocumentId = docId, VersionNo = no, Content = bytes, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), SizeBytes = bytes.Length, SavedById = by, Comment = comment
    };

    // ------------------------------------------------------------------ допуски персоналу

    private async Task<int> SeedCompetenciesAsync()
    {
        var now = DateTime.UtcNow.Date;
        var head = Emp("head");
        // (співробітник, вид, код цілі, діє до через N діб; null — безстроково)
        var rows = new (string Who, string Kind, string Target, int? ValidDays, int AssessedAgo)[]
        {
            ("tech1", "ANALYZER", "OKL-ABL800-URG", 320, 45), ("tech1", "ANALYZER", "OKL-ABL800-ICU", 320, 45), ("tech1", "TEST", "PH", 300, 40), ("tech1", "TEST", "LACTATE", 300, 40), ("tech1", "SECTION", "BIOCHEM", 400, 90),
            ("tech2", "ANALYZER", "OKL-COBAS-C303", 500, 120), ("tech2", "ANALYZER", "OKL-HEMA", 500, 120), ("tech2", "TEST", "GLU", 480, 100), ("tech2", "TEST", "CREAT", 480, 100), ("tech2", "TEST", "WBC", 480, 100), ("tech2", "SECTION", "HEMA", 400, 150),
            ("tech3", "ANALYZER", "OKL-COAG", 18, 340), ("tech3", "ANALYZER", "OKL-EU5600", 420, 80), ("tech3", "TEST", "PT", 200, 160), ("tech3", "TEST", "INR", 200, 160), ("tech3", "SECTION", "COAG", 380, 100),
            ("doctor1", "SECTION", "BIOCHEM", null, 600), ("doctor1", "SECTION", "HEMA", null, 600), ("doctor1", "PROCEDURE", "VERIFY", 600, 200), ("doctor1", "PROCEDURE", "CRITICAL_CALL", 600, 200),
            ("doctor2", "SECTION", "BIOCHEM", null, 500), ("doctor2", "ANALYZER", "OKL-ABL800-URG", 350, 60), ("doctor2", "PROCEDURE", "VERIFY", 600, 180),
            ("bact", "SECTION", "MICRO", null, 700), ("bact", "ANALYZER", "OKL-VITEK2", 450, 90), ("bact", "PROCEDURE", "AST_INTERPRETATION", 500, 120),
            ("nurse", "PROCEDURE", "VENIPUNCTURE", 700, 60), ("senior-nurse", "PROCEDURE", "VENIPUNCTURE", 700, 60)
        };
        var added = 0;
        foreach (var r in rows)
        {
            var id = Id($"competency:{r.Who}:{r.Kind}:{r.Target}");
            if (await _db.Competencies.AnyAsync(c => c.Id == id)) continue;
            _db.Competencies.Add(new LabStaffCompetency
            {
                Id = id, EmployeeId = Emp(r.Who), Kind = r.Kind, TargetCode = r.Target, AssessedAt = now.AddDays(-r.AssessedAgo), ValidUntil = r.ValidDays.HasValue ? now.AddDays(r.ValidDays.Value) : null,
                AssessorId = head, Note = r.Kind == "PROCEDURE" ? "Оцінено за результатами спостереження" : "Допуск за результатами атестації", IsActive = true
            });
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ технологічні карти

    private async Task<int> SeedRouteMapsAsync()
    {
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.Id);
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var maps = new (string Code, string Name, string Section, string Analyzer, bool Default, (string Stage, string Name, int Norm, int Wait, int Tol, string Role)[] Steps)[]
        {
            ("R-BIO", "Біохімія: стандартний маршрут", "BIOCHEM", "OKL-COBAS-C303", true, new[] { ("RECEIVED", "Приймання й сортування", 5, 0, 5, "LAB_TECHNICIAN"), ("CENTRIFUGED", "Центрифугування", 10, 5, 5, "LAB_TECHNICIAN"), ("ON_ANALYZER", "Аналіз на приладі", 20, 10, 10, "LAB_TECHNICIAN"), ("RESULTED", "Валідація результатів", 10, 0, 10, "LAB_DOCTOR") }),
            ("R-HEM", "Гематологія: експрес-маршрут", "HEMA", "OKL-HEMA", true, new[] { ("RECEIVED", "Приймання проби", 3, 0, 2, "LAB_TECHNICIAN"), ("MIXED", "Змішування", 3, 0, 2, "LAB_TECHNICIAN"), ("ON_ANALYZER", "Аналіз на приладі", 8, 4, 5, "LAB_TECHNICIAN"), ("RESULTED", "Валідація результатів", 6, 0, 6, "LAB_DOCTOR") }),
            ("R-COAG", "Коагулологія: маршрут", "COAG", "OKL-COAG", true, new[] { ("RECEIVED", "Приймання проби", 3, 0, 2, "LAB_TECHNICIAN"), ("CENTRIFUGED", "Центрифугування на плазму", 10, 5, 5, "LAB_TECHNICIAN"), ("ON_ANALYZER", "Аналіз на коагулометрі", 12, 6, 6, "LAB_TECHNICIAN"), ("RESULTED", "Валідація результатів", 8, 0, 8, "LAB_DOCTOR") }),
            ("R-URG", "Ургентна лабораторія: CITO-маршрут", "BIOCHEM", "OKL-ABL800-URG", false, new[] { ("RECEIVED", "Приймання CITO-проби", 2, 0, 1, "LAB_TECHNICIAN"), ("ON_ANALYZER", "Аналіз на ABL800", 4, 1, 3, "LAB_TECHNICIAN"), ("RESULTED", "Валідація результатів", 3, 0, 3, "LAB_DOCTOR") })
        };
        var added = 0;
        foreach (var m in maps)
        {
            var id = Id("routemap:" + m.Code);
            if (await _db.RouteMaps.AnyAsync(r => r.Code == m.Code)) continue;
            _db.RouteMaps.Add(new LabRouteMap { Id = id, Code = m.Code, Name = m.Name, SectionCode = m.Section, IsDefault = m.Default, IsActive = true, EscalationMinutes = m.Code == "R-URG" ? 10 : 30, Note = "Норми часу затверджено завідувачем лабораторії" });
            var seq = 0;
            foreach (var s in m.Steps)
            {
                var step = new LabRouteStep
                {
                    Id = Id($"routestep:{m.Code}:{s.Stage}"), RouteId = id, Seq = ++seq, StageCode = s.Stage, Name = s.Name, IsRequired = true, DivisionId = _div.GetValueOrDefault(HoklData.LabKdl), RoleCode = s.Role,
                    AnalyzerId = s.Stage == "ON_ANALYZER" ? analyzers.GetValueOrDefault(m.Analyzer) : null, NormMinutes = s.Norm, NormWaitMinutes = s.Wait, ToleranceMinutes = s.Tol
                };
                if (s.Stage == "ON_ANALYZER") { step.CompetencyKind = "ANALYZER"; step.CompetencyCode = m.Analyzer; }
                step.Checklist = new List<RouteChecklistItem>();
                _db.RouteSteps.Add(step);
            }
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ інтеграції

    private async Task<int> SeedIntegrationsAsync()
    {
        if (await _db.FhirClients.AnyAsync()) return 0;
        await _services.GetRequiredService<MedLink.LIS.Api.Services.Fhir.DemoIntegrationsSeeder>().SeedAsync();
        // демо-організація не належить до партнерів реальних МІС: нейтральні назви замість шаблонних
        foreach (var c in await _db.FhirClients.ToListAsync())
            c.Name = c.Name switch
            {
                "МІС «Поліклініка №1»" => "МІС консультативної поліклініки",
                "Регіональна МІС лікарні" => "МІС районної лікарні",
                "МІС приватної клініки «Здоров'я»" => "МІС приватного медичного центру",
                _ => c.Name
            };
        await _db.SaveChangesAsync();
        return await _db.FhirClients.CountAsync() + await _db.WebhookSubscriptions.CountAsync() + await _db.FhirSubscriptions.CountAsync();
    }

    // ------------------------------------------------------------------ пошта направлень

    private static byte[] MinimalPdf(string text)
    {
        var safe = text.Replace("(", "").Replace(")", "").Replace("\\", "");
        var stream = $"BT /F1 14 Tf 60 760 Td ({safe}) Tj ET";
        var objs = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objs.Length; i++) { offsets.Add(sb.Length); sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objs.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private async Task<int> SeedMailAsync()
    {
        var payers = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic).ToDictionaryAsync(p => p.Code, p => p.Id);
        var now = DateTime.UtcNow;
        var rows = new (string Key, string FromName, string From, string Subject, string Body, string Status, int HoursAgo, string? Payer, string? Attachment)[]
        {
            ("1", "Приймальне відділення Харківського району", "priyom@likarnia-kharkiv.example", "Направлення на дослідження, 6 пацієнтів", "Добрий день! Надсилаємо направлення на лабораторні дослідження. Проби буде доставлено кур'єром до 14:00.", "NEW", 2, "RL-KHARK", "napravlennya-kharkiv.pdf"),
            ("2", "Лікарня Чугуївського району", "lab@likarnia-chuhuiv.example", "Термінове направлення: коагулограма", "Просимо терміново виконати коагулограму пацієнту після операції. Направлення у вкладенні.", "NEW", 3, "RL-CHUH", "napravlennya-chuhuiv.pdf"),
            ("3", "Лікарня Ізюмського району", "ordynatura@likarnia-izium.example", "Направлення на посів і чутливість", "Направляємо матеріал на бактеріологічне дослідження. Просимо повідомити орієнтовний строк.", "IN_PROGRESS", 7, "RL-IZIUM", "napravlennya-izium.pdf"),
            ("4", "Приватний медичний центр", "reception@pmc-likuvalnyi.example", "Гормональна панель, 3 пацієнти", "Направлення на ТТГ, Т4 вільний, вітамін D. Результати просимо надіслати у електронному вигляді.", "IN_PROGRESS", 20, "CK-PMC", "napravlennya-pmc.pdf"),
            ("5", "Лікарня Куп'янського району", "info@likarnia-kupiansk.example", "Уточнення щодо транспортування проб", "Підкажіть, будь ласка, температурний режим для транспортування проб сироватки у літній період.", "PROCESSED", 30, "RL-KUPI", null),
            ("6", "Клініка 1", "zamovlennya@klinika1.example", "Акт звірки за місяць", "Надсилаємо підписаний акт звірки за попередній місяць. Просимо підтвердити отримання.", "PROCESSED", 52, "CK-1", "akt-zvirky.pdf"),
            ("7", "Лікарня Лозівського району", "lab@likarnia-lozova.example", "Направлення: біохімія, 4 пацієнти", "Направлення у вкладенні, проби будуть доставлені завтра зранку.", "NEW", 5, "RL-LOZ", "napravlennya-lozova.pdf"),
            ("8", "Поліклініка № 7", "registratura@poliklinika7.example", "Дублікат направлення", "Просимо вважати направлення від учора анульованим, нове — у вкладенні.", "ARCHIVED", 96, "CK-POLY", "napravlennya-poly7.pdf")
        };
        var year = now.Year;
        var seq = await _db.MailCards.CountAsync(c => c.Number.StartsWith($"РМК-{year}-"));
        var added = 0;
        foreach (var r in rows.OrderByDescending(r => r.HoursAgo))
        {
            var id = Id("mail:" + r.Key);
            if (await _db.MailCards.AnyAsync(c => c.Id == id)) continue;
            var card = new LabMailCard
            {
                Id = id, Number = $"РМК-{year}-{++seq:D5}", MessageId = $"<hokl-f3-{r.Key}@okl-demo.example>", FromAddress = r.From, FromName = r.FromName, Subject = r.Subject, ReceivedAt = now.AddHours(-r.HoursAgo),
                BodyText = r.Body, Status = r.Status, PayerId = r.Payer != null ? payers.GetValueOrDefault(r.Payer) : null, AssigneeId = r.Status == "NEW" ? null : Emp("registrar")
            };
            if (r.Attachment != null)
            {
                var bytes = MinimalPdf("Napravlennya na laboratorne doslidzhennya " + r.Key);
                card.Attachments.Add(new LabMailAttachment { Id = Id("mailatt:" + r.Key), FileName = r.Attachment, ContentType = "application/pdf", SizeBytes = bytes.Length, Content = bytes, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() });
            }
            _db.MailCards.Add(card);
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ норми витрат і списання (економіка тесту)

    private async Task<int> SeedCostAsync()
    {
        if (await _db.CostNorms.AnyAsync()) return 0;
        var items = await _db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.Code, i => i);
        // позиції складу ХОКЛ — упаковки; норма = частка упаковки на один показник
        var norms = new List<(string Test, string Item, decimal Qty)>();
        var analyzerIds = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var since = DateTime.UtcNow.AddDays(-35);
        foreach (var r in HoklData.Reagents.Where(r => r.TestsPerPack > 100 && items.ContainsKey(r.Code) && analyzerIds.ContainsKey(r.Analyzer)))
        {
            var aid = analyzerIds[r.Analyzer];
            var used = await _db.Results.AsNoTracking().Where(x => x.AnalyzerId == aid && x.EnteredAt >= since).Select(x => x.OrderTest!.TestCode).Distinct().ToListAsync();
            foreach (var t in used.Where(t => !norms.Any(n => n.Test == t))) norms.Add((t, r.Code, Math.Round(1m / r.TestsPerPack, 6)));
        }
        var existing = norms.Select(n => n.Test).ToHashSet();
        norms = norms.Where(n => existing.Contains(n.Test) && items.ContainsKey(n.Item)).ToList();
        foreach (var n in norms) _db.CostNorms.Add(new LabCostNorm { Id = Id($"costnorm:{n.Test}:{n.Item}"), TestCode = n.Test, ItemId = items[n.Item].Id, QtyPerTest = n.Qty, Note = "Норма за інструкцією виробника" });
        await _db.SaveChangesAsync();

        // фактичні списання реагентів за 35 діб: за обсягом виконаних показників з перевитратою 3–8 % (повтори, промивки, калібрування)
        var now = DateTime.UtcNow;
        var from = now.Date.AddDays(-35);
        var counts = await _db.Results.AsNoTracking().Where(r => r.EnteredAt >= from && existing.Contains(r.OrderTest!.TestCode))
            .GroupBy(r => new { r.OrderTest!.TestCode, Day = r.EnteredAt.Date }).Select(g => new { g.Key.TestCode, g.Key.Day, N = g.Count() }).ToListAsync();
        var rnd = new Random(20261203);
        var byItemDay = new Dictionary<(string Item, DateTime Day), decimal>();
        foreach (var c in counts)
            foreach (var n in norms.Where(n => n.Test == c.TestCode))
            {
                var key = (n.Item, c.Day);
                byItemDay[key] = byItemDay.GetValueOrDefault(key) + c.N * n.Qty;
            }
        var consumed = new Dictionary<string, decimal>();
        foreach (var kv in byItemDay.OrderBy(k => k.Key.Day))
        {
            var item = items[kv.Key.Item];
            var qty = Math.Round(kv.Value * (decimal)(1.03 + rnd.NextDouble() * 0.05), 3);
            if (qty <= 0) continue;
            consumed[item.Id] = consumed.GetValueOrDefault(item.Id) + qty;
            _db.StockMovements.Add(new LabStockMovement
            {
                Id = Id($"consume:{kv.Key.Item}:{kv.Key.Day:yyyyMMdd}"), ItemId = item.Id, Kind = StockMovementKinds.AutoConsume, Qty = -qty, UnitValue = item.PackPrice, Reason = "Списання за виконаними показниками",
                At = kv.Key.Day.AddHours(23), ActorId = Emp("admin")
            });
        }
        // надходження, що покриває списання, щоб залишки на складі не були від'ємними
        foreach (var (itemId, qty) in consumed)
        {
            var item = items.Values.First(i => i.Id == itemId);
            _db.StockMovements.Add(new LabStockMovement
            {
                Id = Id("receipt:" + item.Code), ItemId = itemId, Kind = StockMovementKinds.Receipt, Qty = Math.Ceiling(qty * 1.5m), UnitValue = item.PackPrice, DocumentNumber = "ПН-" + item.Code[^4..],
                Reason = "Поставка за договором закупівлі", At = from.AddDays(-1), ActorId = Emp("admin")
            });
        }
        await _db.SaveChangesAsync();
        return norms.Count;
    }

    // ------------------------------------------------------------------ робочі штативи

    private async Task<int> SeedRacksAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var specs = new (string Code, string Name, string Kind, string? Division, string? Analyzer, int Positions, int Fill)[]
        {
            ("SORT-1", "Сортування: вхідні проби КДЛ", "DEPARTMENT", HoklData.LabKdl, null, 50, 22),
            ("URG-1", "Ургентна лабораторія: вхідні проби", "DEPARTMENT", HoklData.LabUrgent, null, 24, 9),
            ("BIO-1", "cobas pure c 303: штатив 1", "ANALYZER", null, "OKL-COBAS-C303", 20, 14),
            ("HEM-1", "Sysmex XN: штатив 1", "ANALYZER", null, "OKL-HEMA", 10, 8),
            ("COAG-1", "Sysmex CA: штатив 1", "ANALYZER", null, "OKL-COAG", 10, 6),
            ("IMM-1", "cobas pure e 402: штатив 1", "ANALYZER", null, "OKL-COBAS-E402", 10, 0)
        };
        // свіжі прийняті проби історії (за останню добу), кожна лише в одному штативі
        var samples = await _db.Samples.AsNoTracking().Where(s => s.Status == SampleStatuses.Received && s.ReceivedAt != null && s.Order!.PathologyKind == null && s.Order.LabDepartment == null)
            .OrderByDescending(s => s.ReceivedAt).Select(s => new { s.Id, s.Barcode, s.ReceivedAt }).Take(120).ToListAsync();
        var used = 0;
        var added = 0;
        foreach (var s in specs)
        {
            var id = Id("rack:" + s.Code);
            if (await _db.WorkRacks.AnyAsync(r => r.Code == s.Code)) continue;
            var rack = new LabWorkRack
            {
                Id = id, Code = s.Code, Name = s.Name, Kind = s.Kind, DepartmentId = s.Division != null ? _div.GetValueOrDefault(s.Division) : null, AnalyzerId = s.Analyzer != null ? analyzers.GetValueOrDefault(s.Analyzer) : null,
                PositionsCount = s.Positions, Status = s.Fill > 0 ? "IN_USE" : "FREE", IsActive = true
            };
            _db.WorkRacks.Add(rack);
            for (var p = 1; p <= s.Fill && used < samples.Count; p++, used++)
            {
                var sample = samples[used];
                _db.WorkRackPositions.Add(new LabWorkRackPosition
                {
                    Id = Id($"rackpos:{s.Code}:{p}"), TenantId = _db.CurrentTenantId, RackId = id, Position = p, SampleId = sample.Id, Barcode = sample.Barcode, PlacedAt = (sample.ReceivedAt ?? DateTime.UtcNow).AddMinutes(4), PlacedById = Emp("tech2")
                });
            }
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ електронна черга (на сьогодні)

    private async Task<int> SeedQueueAsync()
    {
        var services = await _db.QueueServices.ToListAsync();
        LabQueueService EnsureService(string code, string name, string kind, int sla, int order)
        {
            var s = services.FirstOrDefault(x => x.Code == code);
            if (s != null) return s;
            s = new LabQueueService { Code = code, Name = name, Kind = kind, SlaMinutes = sla, SortOrder = order, IsActive = true };
            _db.QueueServices.Add(s); services.Add(s);
            return s;
        }
        var blood = EnsureService("BLD", "Забір крові", QueueServiceKinds.Blood, 15, 1);
        var material = EnsureService("MAT", "Здача біоматеріалу", QueueServiceKinds.Material, 10, 2);
        var results = EnsureService("RES", "Отримання результатів", QueueServiceKinds.Results, 5, 3);
        var rooms = await _db.QueueRooms.ToListAsync();
        LabQueueRoom EnsureRoom(string code, string name, string codes)
        {
            var r = rooms.FirstOrDefault(x => x.Code == code);
            if (r != null) return r;
            r = new LabQueueRoom { Code = code, Name = name, ServiceCodes = codes, IsActive = true };
            _db.QueueRooms.Add(r); rooms.Add(r);
            return r;
        }
        var k1 = EnsureRoom("K1", "Кабінет забору № 1", "BLD");
        var k2 = EnsureRoom("K2", "Кабінет забору № 2", "BLD,MAT");
        var reg = EnsureRoom("REG", "Вікно реєстратури", "RES,MAT");
        await _db.SaveChangesAsync();

        var patients = await _db.Patients.AsNoTracking().Where(p => p.Caption != null && !p.Caption.StartsWith("Невідом")).OrderBy(p => p.Id).Select(p => p.Id).Take(24).ToListAsync();
        var zone = LabClock.Zone(null);
        var day = ElectronicQueueService.Day(DateTime.UtcNow, zone);
        var seqs = await _db.QueueTickets.Where(t => t.QueueDay == day).GroupBy(t => t.ServiceCode).Select(g => new { g.Key, Max = g.Max(t => t.Seq) }).ToDictionaryAsync(x => x.Key, x => x.Max);
        var now = DateTime.UtcNow;
        var open = LocalToUtc(DateTime.UtcNow.ToLab(zone).Date.AddHours(7.5));
        var sinceOpen = (int)Math.Max(170, (now - open).TotalMinutes);
        var n = 0;
        void Ticket(LabQueueService s, string status, int minutesAgo, LabQueueRoom? room, string priority = QueuePriorities.Normal, string source = "KIOSK")
        {
            var seq = seqs.GetValueOrDefault(s.Code) + 1; seqs[s.Code] = seq;
            var issued = now.AddMinutes(-minutesAgo);
            var t = new LabQueueTicket
            {
                ServiceId = s.Id, ServiceCode = s.Code, QueueDay = day, Seq = seq, Number = $"{s.Code}-{seq:000}", Priority = priority, Status = status, Source = source, IssuedAt = issued, WaitingSince = issued,
                AccessCode = Guid.NewGuid().ToString("N")[..16], PatientId = patients.Count == 0 ? null : patients[n % patients.Count], IssuedById = source == "DESK" ? Emp("registrar") : null
            };
            n++;
            if (status is QueueTicketStatuses.Called or QueueTicketStatuses.Serving or QueueTicketStatuses.Done)
            {
                t.CalledAt = issued.AddMinutes(Math.Min(Math.Max(1, minutesAgo - 1), 4 + n % 9)); t.CallCount = 1; t.RoomId = room?.Id; t.RoomName = room?.Name;
                t.CalledById = n % 2 == 0 ? Emp("nurse") : Emp("registrar");
            }
            if (status is QueueTicketStatuses.Serving or QueueTicketStatuses.Done) t.ServingAt = t.CalledAt!.Value.AddMinutes(1);
            if (status == QueueTicketStatuses.Done) t.DoneAt = t.ServingAt!.Value.AddMinutes(6);
            if (status == QueueTicketStatuses.NoShow) { t.CalledAt = issued.AddMinutes(10); t.CallCount = 3; t.NoShowAt = issued.AddMinutes(14); t.RoomId = room?.Id; t.RoomName = room?.Name; }
            _db.QueueTickets.Add(t);
        }
        // обслуговані від відкриття й до зараз: частота ~ кожні 8–12 хв, плюс поточна черга
        for (var m = sinceOpen; m > 30; m -= 7 + n % 5) Ticket(blood, QueueTicketStatuses.Done, m, n % 2 == 0 ? k1 : k2);
        Ticket(blood, QueueTicketStatuses.NoShow, Math.Min(sinceOpen, 130), k1);
        foreach (var m in new[] { 170, 120, 70 }) Ticket(material, QueueTicketStatuses.Done, Math.Min(sinceOpen, m), k2);
        foreach (var m in new[] { 150, 90, 40 }) Ticket(results, QueueTicketStatuses.Done, Math.Min(sinceOpen, m), reg, source: "DESK");
        Ticket(blood, QueueTicketStatuses.Serving, 22, k1);
        Ticket(blood, QueueTicketStatuses.Called, 15, k2);
        Ticket(blood, QueueTicketStatuses.Waiting, 12, null, QueuePriorities.Cito);
        Ticket(blood, QueueTicketStatuses.Waiting, 9, null, QueuePriorities.Benefit);
        Ticket(blood, QueueTicketStatuses.Waiting, 7, null);
        Ticket(blood, QueueTicketStatuses.Waiting, 4, null, QueuePriorities.Child);
        Ticket(blood, QueueTicketStatuses.Waiting, 2, null);
        Ticket(material, QueueTicketStatuses.Waiting, 6, null);
        Ticket(results, QueueTicketStatuses.Waiting, 3, null, source: "DESK");
        await _db.SaveChangesAsync();
        return n;
    }

    // ------------------------------------------------------------------ журнал відділення за сьогодні

    private async Task<int> SeedJournalAsync()
    {
        var zone = LabClock.Zone(null);
        var dayStart = LocalToUtc(DateTime.UtcNow.ToLab(zone).Date.AddDays(-1));
        var section = _services.GetRequiredService<SectionJournalService>();
        var samples = await _db.Samples.AsNoTracking().Where(s => s.ReceivedAt != null && s.ReceivedAt >= dayStart && s.Status == SampleStatuses.Received && s.Order!.PathologyKind == null && s.Order.LabDepartment == null
                                                                     && !_db.JournalEntries.Any(j => j.SampleId == s.Id))
            .OrderBy(s => s.ReceivedAt).Select(s => s.Id).Take(1200).ToListAsync();
        var created = 0;
        foreach (var chunk in samples.Chunk(100))
        {
            var rows = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Tests).Where(s => chunk.Contains(s.Id)).ToListAsync();
            foreach (var s in rows)
                foreach (var e in await Register(section, s))
                    created++;
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
        return created;

        async Task<List<LabSectionJournalEntry>> Register(SectionJournalService svc, LabOrderSample s)
        {
            var list = await svc.RegisterSampleAsync(s, s.Order!);
            // час реєстрації — за часом приймання проби
            foreach (var e in list) e.RegisteredAt = s.ReceivedAt ?? e.RegisteredAt;
            return list;
        }
    }
}

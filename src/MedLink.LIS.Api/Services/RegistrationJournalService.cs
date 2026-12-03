// Реєстраційні журнали лабораторії: керування журналами, перегляд записів, виправлення (запис із причиною), друк PDF.
using System.Globalization;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class RegJournalRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = RegJournalKinds.Referrals;
    public string? LabSectionId { get; set; }
    public string NumberMask { get; set; } = "{yyyy}-{seq6}";
    public string ResetPeriod { get; set; } = JournalResetPeriods.Year;
    public string? FormBasis { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RegCorrectionRequest
{
    public string Reason { get; set; } = "";
    public string? PatientName { get; set; }
    public string? TestsText { get; set; }
    public string? ResultsText { get; set; }
    public string? Note { get; set; }
}

public sealed class RegJournalService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public RegJournalService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    // ------------------------------------------------------------------ журнали
    private static object ToDto(LabRegJournal j, int entries) => new
    {
        j.Id, j.Code, j.Name, j.Kind, j.LabSectionId, sectionName = j.Section?.Name, j.NumberMask, j.ResetPeriod, j.FormBasis, j.IsActive, entriesCount = entries,
        sampleNumber = SectionJournalService.FormatMask(j.NumberMask, DateTime.UtcNow, 1, 0)
    };

    public async Task<List<object>> ListAsync(string? kind, string? sectionId, bool? isActive)
    {
        var q = _db.RegJournals.AsNoTracking().Include(j => j.Section).Where(j => j.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(j => j.Kind == kind);
        if (!string.IsNullOrWhiteSpace(sectionId)) q = q.Where(j => j.LabSectionId == sectionId);
        if (isActive != null) q = q.Where(j => j.IsActive == isActive);
        var items = await q.OrderBy(j => j.Kind).ThenBy(j => j.Name).ToListAsync();
        var counts = await _db.RegEntries.AsNoTracking().GroupBy(e => e.JournalId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
        return items.Select(j => ToDto(j, counts.GetValueOrDefault(j.Id))).ToList();
    }

    private async Task<LabRegJournal> LoadAsync(string id) =>
        await _db.RegJournals.Include(j => j.Section).FirstOrDefaultAsync(j => (j.Id == id || j.Code == id) && j.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Журнал", id);

    private async Task ValidateAsync(RegJournalRequest r, string? selfId)
    {
        if (string.IsNullOrWhiteSpace(r.Code)) throw ValidationException.Field("code", "Вкажіть код журналу");
        if (string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть назву журналу");
        if (!RegJournalKinds.All.Contains(r.Kind)) throw ValidationException.Field("kind", "Невідомий вид журналу");
        if (r.ResetPeriod != JournalResetPeriods.Year && r.ResetPeriod != JournalResetPeriods.Never) throw ValidationException.Field("resetPeriod", "Обнулення: щороку (YEAR) або ніколи (NEVER)");
        if (!r.NumberMask.Contains("{seq")) throw ValidationException.Field("numberMask", "Формат номера має містити {seq} або {seqN}");
        var code = r.Code.Trim().ToUpperInvariant();
        if (await _db.RegJournals.AnyAsync(j => j.Code == code && j.Id != selfId && j.RecordState != RecordStates.Deleted)) throw new ConflictException($"Журнал з кодом {code} уже існує");
        if (!string.IsNullOrWhiteSpace(r.LabSectionId) && !await _db.Sections.AnyAsync(s => s.Id == r.LabSectionId)) throw ValidationException.Field("labSectionId", "Підрозділ не знайдено");
    }

    private static void Apply(LabRegJournal j, RegJournalRequest r)
    {
        j.Code = r.Code.Trim().ToUpperInvariant(); j.Name = r.Name.Trim(); j.Kind = r.Kind; j.LabSectionId = string.IsNullOrWhiteSpace(r.LabSectionId) ? null : r.LabSectionId;
        j.NumberMask = r.NumberMask.Trim(); j.ResetPeriod = r.ResetPeriod; j.FormBasis = string.IsNullOrWhiteSpace(r.FormBasis) ? null : r.FormBasis.Trim(); j.IsActive = r.IsActive;
    }

    public async Task<object> CreateAsync(RegJournalRequest r)
    {
        await ValidateAsync(r, null);
        var j = new LabRegJournal();
        Apply(j, r);
        _db.RegJournals.Add(j);
        _audit.Log("CREATE", "lab_reg_journal", j.Id, null, new { j.Code, j.Name, j.Kind, j.NumberMask, j.ResetPeriod });
        await _db.SaveChangesAsync();
        return ToDto(await LoadAsync(j.Id), 0);
    }

    public async Task<object> UpdateAsync(string id, RegJournalRequest r)
    {
        var j = await LoadAsync(id);
        await ValidateAsync(r, j.Id);
        var hasEntries = await _db.RegEntries.AnyAsync(e => e.JournalId == j.Id);
        if (hasEntries && r.Kind != j.Kind) throw new ConflictException("Вид журналу з записами змінити не можна");
        var before = new { j.Name, j.NumberMask, j.ResetPeriod, j.LabSectionId, j.IsActive };
        Apply(j, r);
        _audit.Log("UPDATE", "lab_reg_journal", j.Id, before, new { j.Name, j.NumberMask, j.ResetPeriod, j.LabSectionId, j.IsActive });
        await _db.SaveChangesAsync();
        return ToDto(await LoadAsync(j.Id), await _db.RegEntries.CountAsync(e => e.JournalId == j.Id));
    }

    // ------------------------------------------------------------------ записи
    private IQueryable<LabRegEntry> Filter(string? journalId, string? kind, string? sectionId, DateTime? from, DateTime? to, string? search)
    {
        var q = _db.RegEntries.AsNoTracking().Include(e => e.Journal).ThenInclude(j => j!.Section).Where(e => e.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(journalId)) q = q.Where(e => e.JournalId == journalId);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(e => e.Journal!.Kind == kind);
        if (!string.IsNullOrWhiteSpace(sectionId)) q = q.Where(e => e.Journal!.LabSectionId == sectionId);
        if (from != null) q = q.Where(e => e.RegisteredAt >= from.Value.Date.ToUniversalTime());
        if (to != null) q = q.Where(e => e.RegisteredAt < to.Value.Date.AddDays(1).ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(e => e.RegNumber.Contains(s) || (e.PatientName != null && e.PatientName.Contains(s)) || (e.OrderNumber != null && e.OrderNumber.Contains(s)) || (e.Barcodes != null && e.Barcodes.Contains(s)));
        }
        return q;
    }

    private static object ToEntryDto(LabRegEntry e, HashSet<string> corrected, Dictionary<string, string> numbers) => new
    {
        e.Id, e.JournalId, journalName = e.Journal?.Name, journalKind = e.Journal?.Kind, sectionName = e.Journal?.Section?.Name, e.SequenceValue, e.RegNumber, e.RegisteredAt, e.SourceKind, e.OrderId, e.OrderNumber,
        e.PatientName, e.Origin, e.Barcodes, e.TestsText, e.ResultsText, e.ExecutorName, e.Note, e.CorrectsEntryId, correctsNumber = e.CorrectsEntryId != null ? numbers.GetValueOrDefault(e.CorrectsEntryId) : null,
        e.CorrectionReason, isCorrected = corrected.Contains(e.Id)
    };

    private async Task<(HashSet<string> Corrected, Dictionary<string, string> Numbers)> CorrectionInfoAsync(List<LabRegEntry> items)
    {
        var ids = items.Select(i => i.Id).ToList();
        var corrected = (await _db.RegEntries.AsNoTracking().Where(e => e.CorrectsEntryId != null && ids.Contains(e.CorrectsEntryId)).Select(e => e.CorrectsEntryId!).ToListAsync()).ToHashSet();
        var refs = items.Where(i => i.CorrectsEntryId != null).Select(i => i.CorrectsEntryId!).Distinct().ToList();
        var numbers = refs.Count == 0 ? new Dictionary<string, string>() : await _db.RegEntries.AsNoTracking().Where(e => refs.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.RegNumber);
        return (corrected, numbers);
    }

    public async Task<PagedResult<object>> EntriesAsync(string? journalId, string? kind, string? sectionId, DateTime? from, DateTime? to, string? search, PagingQuery paging)
    {
        var q = Filter(journalId, kind, sectionId, from, to, search);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(e => e.RegisteredAt).ThenByDescending(e => e.SequenceValue).Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        var (corrected, numbers) = await CorrectionInfoAsync(items);
        return new PagedResult<object> { Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize, Items = items.Select(e => ToEntryDto(e, corrected, numbers)).ToList() };
    }

    public async Task<List<object>> OrderRegistrationsAsync(string orderId)
    {
        var items = await _db.RegEntries.AsNoTracking().Include(e => e.Journal).Where(e => e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.RecordState != RecordStates.Deleted)
            .OrderBy(e => e.RegisteredAt).ToListAsync();
        return items.Select(e => (object)new { e.Id, e.JournalId, journalName = e.Journal?.Name, e.RegNumber, e.RegisteredAt }).ToList();
    }

    // ------------------------------------------------------------------ виправлення
    public async Task<object> CorrectAsync(string entryId, RegCorrectionRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Trim().Length < 3) throw ValidationException.Field("reason", "Вкажіть причину виправлення");
        var src = await _db.RegEntries.Include(e => e.Journal).FirstOrDefaultAsync(e => e.Id == entryId && e.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Запис журналу", entryId);
        if (src.Journal is not { IsActive: true }) throw new ConflictException("Журнал неактивний");
        if (r.PatientName == null && r.TestsText == null && r.ResultsText == null && r.Note == null) throw ValidationException.Field("reason", "Вкажіть, що саме виправляється");
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        var at = DateTime.UtcNow;
        var (seq, period, number) = await RegistrationJournalEngine.NextAsync(_db, src.Journal, at, CancellationToken.None);
        var e = new LabRegEntry
        {
            JournalId = src.JournalId, SequenceValue = seq, PeriodKey = period, RegNumber = number, RegisteredAt = at, SourceKind = RegEntrySources.Correction,
            OrderId = src.OrderId, OrderNumber = src.OrderNumber, PatientName = r.PatientName ?? src.PatientName, Origin = src.Origin, Barcodes = src.Barcodes,
            TestsText = r.TestsText ?? src.TestsText, ResultsText = r.ResultsText ?? src.ResultsText, ExecutorName = _current.IsResolved ? _current.FullName : null,
            RegisteredById = _current.IsResolved ? _current.EmployeeId : null, Note = r.Note ?? src.Note, CorrectsEntryId = src.Id, CorrectionReason = r.Reason.Trim()
        };
        _db.RegEntries.Add(e);
        _audit.Log("JOURNAL_CORRECT", "lab_reg_entry", e.Id, new { src.RegNumber, src.PatientName, src.TestsText, src.ResultsText, src.Note }, new { e.RegNumber, e.PatientName, e.TestsText, e.ResultsText, e.Note, e.CorrectionReason }, e.CorrectionReason);
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        e.Journal = src.Journal;
        return ToEntryDto(e, new HashSet<string>(), new Dictionary<string, string> { [src.Id] = src.RegNumber });
    }

    // ------------------------------------------------------------------ друк
    private static string[] Columns(string kind) => kind switch
    {
        RegJournalKinds.SectionResults => new[] { "Реєстр. №", "Дата, час", "№ замовлення", "Штрихкод", "ПІБ пацієнта", "Дослідження", "Результат", "Виконавець", "Примітка" },
        RegJournalKinds.Qc => new[] { "Реєстр. №", "Дата, час", "Прилад", "Контрольний матеріал, лот", "Показник", "Результат контролю", "Виконавець", "Примітка" },
        _ => new[] { "Реєстр. №", "Дата, час надходження", "№ замовлення", "Штрихкод проби", "ПІБ пацієнта", "Звідки направлено", "Дослідження", "Реєстратор", "Примітка" }
    };

    private static string[] Row(LabRegEntry e, HashSet<string> corrected, Dictionary<string, string> numbers)
    {
        var dt = e.RegisteredAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        var note = new List<string>();
        if (e.CorrectsEntryId != null) note.Add($"Виправлення запису № {numbers.GetValueOrDefault(e.CorrectsEntryId)}: {e.CorrectionReason}");
        if (corrected.Contains(e.Id)) note.Add("виправлено наступним записом");
        if (!string.IsNullOrWhiteSpace(e.Note)) note.Add(e.Note!);
        var n = string.Join("; ", note);
        return e.Journal?.Kind switch
        {
            RegJournalKinds.SectionResults => new[] { e.RegNumber, dt, e.OrderNumber ?? "", e.Barcodes ?? "", e.PatientName ?? "", e.TestsText ?? "", e.ResultsText ?? "", e.ExecutorName ?? "", n },
            RegJournalKinds.Qc => new[] { e.RegNumber, dt, e.Origin ?? "", e.Barcodes ?? "", e.TestsText ?? "", e.ResultsText ?? "", e.ExecutorName ?? "", n },
            _ => new[] { e.RegNumber, dt, e.OrderNumber ?? "", e.Barcodes ?? "", e.PatientName ?? "", e.Origin ?? "", e.TestsText ?? "", e.ExecutorName ?? "", n }
        };
    }

    /// <summary>PDF журналу в стандартній формі: шапка, графи, нумерація сторінок, місця підписів.
    /// Для вклеювання аркуша: date + shiftFrom/shiftTo (години доби) — записи за день або зміну.</summary>
    public async Task<(byte[] Pdf, string FileName)> PdfAsync(string journalId, DateTime? from, DateTime? to, DateTime? date, int? shiftFromHour, int? shiftToHour)
    {
        var j = await LoadAsync(journalId);
        var q = _db.RegEntries.AsNoTracking().Include(e => e.Journal).Where(e => e.JournalId == j.Id && e.RecordState != RecordStates.Deleted);
        string period;
        string? shift = null;
        if (date != null)
        {
            var from0 = date.Value.Date.AddHours(shiftFromHour ?? 0);
            var to0 = shiftToHour == null ? date.Value.Date.AddDays(1) : shiftToHour > (shiftFromHour ?? 0) ? date.Value.Date.AddHours(shiftToHour.Value) : date.Value.Date.AddDays(1).AddHours(shiftToHour.Value);
            q = q.Where(e => e.RegisteredAt >= from0.ToUniversalTime() && e.RegisteredAt < to0.ToUniversalTime());
            period = $"за {date.Value:dd.MM.yyyy}";
            if (shiftFromHour != null || shiftToHour != null) shift = $"зміна {(shiftFromHour ?? 0):00}:00–{(shiftToHour ?? 24) % 24:00}:00";
        }
        else
        {
            if (from != null) q = q.Where(e => e.RegisteredAt >= from.Value.Date.ToUniversalTime());
            if (to != null) q = q.Where(e => e.RegisteredAt < to.Value.Date.AddDays(1).ToUniversalTime());
            period = from == null && to == null ? "за весь час" : $"за період {(from?.ToString("dd.MM.yyyy") ?? "…")} — {(to?.ToString("dd.MM.yyyy") ?? "…")}";
        }
        var items = await q.OrderBy(e => e.SequenceValue).ThenBy(e => e.RegisteredAt).ToListAsync();
        var (corrected, numbers) = await CorrectionInfoAsync(items);
        var cols = Columns(j.Kind);
        var rows = items.Select(e => Row(e, corrected, numbers)).ToList();
        _audit.Log("JOURNAL_PRINT", "lab_reg_journal", j.Id, null, new { j.Code, period, shift, rows = rows.Count });
        var pdf = Render(j, cols, rows, period, shift, date != null);
        await _db.SaveChangesAsync();
        return (pdf, $"journal-{j.Code}-{(date ?? DateTime.UtcNow):yyyyMMdd}.pdf");
    }

    private static byte[] Render(LabRegJournal j, string[] cols, List<string[]> rows, string period, string? shift, bool sheet)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        var widths = cols.Length == 9 ? new float[] { 1.1f, 1.5f, 1.3f, 1.4f, 2.4f, 2f, 3.2f, 1.7f, 2.4f } : new float[] { 1.1f, 1.5f, 1.8f, 2.2f, 1.2f, 3.6f, 1.7f, 2.4f };
        return Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(8).FontFamily("Lato"));
            page.Header().Column(h =>
            {
                h.Item().AlignCenter().Text(j.Name.ToUpperInvariant()).FontSize(13).Bold();
                h.Item().AlignCenter().Text(sheet ? $"Аркуш журналу {period}{(shift != null ? ", " + shift : "")}" : $"Журнал {period}").FontSize(9);
                h.Item().PaddingTop(2).Row(r =>
                {
                    r.RelativeItem().Text($"Підрозділ: {(j.Section?.Name ?? "усі підрозділи")}");
                    r.RelativeItem().AlignCenter().Text(j.FormBasis ?? "");
                    r.RelativeItem().AlignRight().Text("Журнал № " + j.Code);
                });
                h.Item().PaddingBottom(4);
            });
            page.Content().Table(table =>
            {
                table.ColumnsDefinition(cd => { foreach (var w in widths) cd.RelativeColumn(w); });
                table.Header(h =>
                {
                    for (var i = 0; i < cols.Length; i++) h.Cell().Background("#EEF3F9").Border(0.5f).Padding(2).AlignCenter().Text(cols[i]).Bold();
                    // номери граф — як у паперових журналах
                    for (var i = 0; i < cols.Length; i++) h.Cell().Border(0.5f).Padding(1).AlignCenter().Text((i + 1).ToString()).FontSize(7);
                });
                foreach (var r in rows)
                    for (var i = 0; i < cols.Length; i++) table.Cell().Border(0.5f).BorderColor("#8895A5").Padding(2).Text(i < r.Length ? r[i] : "");
                if (rows.Count == 0) table.Cell().ColumnSpan((uint)cols.Length).Border(0.5f).Padding(6).Text("Записів за вибраний період немає.");
                table.Cell().ColumnSpan((uint)cols.Length).PaddingTop(16).Column(sig =>
                {
                    sig.Item().Text("Записів на аркуші: " + rows.Count);
                    sig.Item().PaddingTop(10).Text("Відповідальний за ведення журналу ______________________ / ______________________ /");
                    sig.Item().PaddingTop(8).Text("Завідувач підрозділу ______________________ / ______________________ /          Дата ____ . ____ . ________");
                });
            });
            page.Footer().Row(r =>
            {
                r.RelativeItem().Text($"{j.Name} · {period}");
                r.RelativeItem().AlignRight().Text(x => { x.Span("Сторінка "); x.CurrentPageNumber(); x.Span(" з "); x.TotalPages(); });
            });
        })).GeneratePdf();
    }
}

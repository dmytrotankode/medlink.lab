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
    // RN1: налаштування нумерації (null — без змін / типове значення)
    public string? AssignOn { get; set; }
    public bool? AllowManual { get; set; }
    public string? ManualPattern { get; set; }
    public int? BackdateMaxHours { get; set; }
    public string? ReuseFreed { get; set; }
    public List<string>? PrintColumns { get; set; }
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
        sampleNumber = RegistrationJournalEngine.Format(j, DateTime.UtcNow, 1, 1),
        j.AssignOn, j.AllowManual, j.ManualPattern, j.BackdateMaxHours, j.ReuseFreed, printColumns = RegJournalPrintLayout.ColumnsOf(j).Select(c => c.Key), availableColumns = RegJournalPrintLayout.Available(j.Kind).Select(c => new { key = c.Key, title = c.Title })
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
        if (!JournalResetPeriods.All.Contains(r.ResetPeriod)) throw ValidationException.Field("resetPeriod", "Обнулення: щороку (YEAR), щомісяця (MONTH), щодня (DAY) або ніколи (NEVER)");
        if (!r.NumberMask.Contains("{seq")) throw ValidationException.Field("numberMask", "Формат номера має містити {seq} або {seqN}");
        if (r.AssignOn != null && !RegAssignOn.All.Contains(r.AssignOn)) throw ValidationException.Field("assignOn", "Момент присвоєння: ORDER_CREATED | DISTRIBUTED | SAMPLE_RECEIVED | WORK_STARTED");
        if (r.ReuseFreed != null && !RegReuseFreed.All.Contains(r.ReuseFreed)) throw ValidationException.Field("reuseFreed", "Звільнені номери: NEVER | MANUAL_CONFIRM");
        if (r.BackdateMaxHours is < 1 or > 2160) throw ValidationException.Field("backdateMaxHours", "Фактичний час: від 1 до 2160 год");
        if (!string.IsNullOrWhiteSpace(r.ManualPattern))
            try { _ = new System.Text.RegularExpressions.Regex(r.ManualPattern); } catch (ArgumentException) { throw ValidationException.Field("manualPattern", "Некоректний формат ручного номера (регулярний вираз)"); }
        if (r.PrintColumns != null && r.PrintColumns.Any(c => RegJournalPrintLayout.Available(r.Kind).All(a => a.Key != c))) throw ValidationException.Field("printColumns", "Невідома графа друку");
        if (r.Kind == RegJournalKinds.Section && string.IsNullOrWhiteSpace(r.LabSectionId)) throw ValidationException.Field("labSectionId", "Для журналу відділення вкажіть підрозділ");
        if (r.Kind == RegJournalKinds.Section && await _db.RegJournals.AnyAsync(j => j.Kind == RegJournalKinds.Section && j.LabSectionId == r.LabSectionId && j.Id != selfId && j.RecordState != RecordStates.Deleted))
            throw new ConflictException("Журнал цього відділення вже існує");
        var code = r.Code.Trim().ToUpperInvariant();
        if (await _db.RegJournals.AnyAsync(j => j.Code == code && j.Id != selfId && j.RecordState != RecordStates.Deleted)) throw new ConflictException($"Журнал з кодом {code} уже існує");
        if (!string.IsNullOrWhiteSpace(r.LabSectionId) && !await _db.Sections.AnyAsync(s => s.Id == r.LabSectionId)) throw ValidationException.Field("labSectionId", "Підрозділ не знайдено");
    }

    private static void Apply(LabRegJournal j, RegJournalRequest r)
    {
        j.Code = r.Code.Trim().ToUpperInvariant(); j.Name = r.Name.Trim(); j.Kind = r.Kind; j.LabSectionId = string.IsNullOrWhiteSpace(r.LabSectionId) ? null : r.LabSectionId;
        j.NumberMask = r.NumberMask.Trim(); j.ResetPeriod = r.ResetPeriod; j.FormBasis = string.IsNullOrWhiteSpace(r.FormBasis) ? null : r.FormBasis.Trim(); j.IsActive = r.IsActive;
        if (r.AssignOn != null) j.AssignOn = r.AssignOn;
        if (r.AllowManual != null) j.AllowManual = r.AllowManual.Value;
        if (r.ManualPattern != null) j.ManualPattern = string.IsNullOrWhiteSpace(r.ManualPattern) ? null : r.ManualPattern.Trim();
        if (r.BackdateMaxHours != null) j.BackdateMaxHours = r.BackdateMaxHours.Value;
        if (r.ReuseFreed != null) j.ReuseFreed = r.ReuseFreed;
        if (r.PrintColumns != null) j.PrintColumnsJson = r.PrintColumns.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(r.PrintColumns);
    }

    private static object Snapshot(LabRegJournal j) => new { j.Name, j.NumberMask, j.ResetPeriod, j.LabSectionId, j.IsActive, j.AssignOn, j.AllowManual, j.ManualPattern, j.BackdateMaxHours, j.ReuseFreed, j.PrintColumnsJson };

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
        var before = Snapshot(j);
        Apply(j, r);
        _audit.Log("REG_JOURNAL_UPDATED", "lab_reg_journal", j.Id, before, Snapshot(j));
        await _db.SaveChangesAsync();
        return ToDto(await LoadAsync(j.Id), await _db.RegEntries.CountAsync(e => e.JournalId == j.Id));
    }

    // ------------------------------------------------------------------ записи
    private IQueryable<LabRegEntry> Filter(string? journalId, string? kind, string? sectionId, DateTime? from, DateTime? to, string? search, string? status = null)
    {
        var q = _db.RegEntries.AsNoTracking().Include(e => e.Journal).ThenInclude(j => j!.Section).Where(e => e.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(journalId)) q = q.Where(e => e.JournalId == journalId);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(e => e.Journal!.Kind == kind);
        if (!string.IsNullOrWhiteSpace(sectionId)) q = q.Where(e => e.Journal!.LabSectionId == sectionId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(e => e.Status == status);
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
        e.CorrectionReason, isCorrected = corrected.Contains(e.Id),
        e.Status, e.NumberSource, e.IsBackdated, e.BackdateReason, e.RecordedAt, e.NumberChanged, e.AnnulReason, e.AnnulledAt, e.Biomaterial
    };

    private async Task<(HashSet<string> Corrected, Dictionary<string, string> Numbers)> CorrectionInfoAsync(List<LabRegEntry> items)
    {
        var ids = items.Select(i => i.Id).ToList();
        var corrected = (await _db.RegEntries.AsNoTracking().Where(e => e.CorrectsEntryId != null && ids.Contains(e.CorrectsEntryId)).Select(e => e.CorrectsEntryId!).ToListAsync()).ToHashSet();
        var refs = items.Where(i => i.CorrectsEntryId != null).Select(i => i.CorrectsEntryId!).Distinct().ToList();
        var numbers = refs.Count == 0 ? new Dictionary<string, string>() : await _db.RegEntries.AsNoTracking().Where(e => refs.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.RegNumber);
        return (corrected, numbers);
    }

    public async Task<PagedResult<object>> EntriesAsync(string? journalId, string? kind, string? sectionId, DateTime? from, DateTime? to, string? search, PagingQuery paging, string? status = null)
    {
        var q = Filter(journalId, kind, sectionId, from, to, search, status);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(e => e.RegisteredAt).ThenByDescending(e => e.SequenceValue).Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        var (corrected, numbers) = await CorrectionInfoAsync(items);
        return new PagedResult<object> { Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize, Items = items.Select(e => ToEntryDto(e, corrected, numbers)).ToList() };
    }

    public async Task<List<object>> OrderRegistrationsAsync(string orderId)
    {
        var items = await _db.RegEntries.AsNoTracking().Include(e => e.Journal).Where(e => e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.RecordState != RecordStates.Deleted)
            .OrderBy(e => e.RegisteredAt).ToListAsync();
        return items.Select(e => (object)new { e.Id, e.JournalId, journalName = e.Journal?.Name, journalCode = e.Journal?.Code, journalKind = e.Journal?.Kind, e.RegNumber, e.RegisteredAt, e.Status, source = e.NumberSource, e.IsBackdated, e.NumberChanged, e.AnnulReason }).ToList();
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
            JournalId = src.JournalId, SequenceValue = seq, PeriodKey = period, RegNumber = number, ActiveNumber = number, RecordedAt = at, RegisteredAt = at, SourceKind = RegEntrySources.Correction,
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
    private async Task<Dictionary<string, List<LabRegNumberChange>>> ChangesOfAsync(List<LabRegEntry> items)
    {
        var ids = items.Where(i => i.NumberChanged).Select(i => i.Id).ToList();
        if (ids.Count == 0) return new();
        return (await _db.RegNumberChanges.AsNoTracking().Where(c => ids.Contains(c.EntryId)).OrderBy(c => c.ChangedAt).ToListAsync()).GroupBy(c => c.EntryId).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>PDF журналу в стандартній формі: шапка, графи, нумерація сторінок, місця підписів.
    /// Для вклеювання аркуша: date + shiftFrom/shiftTo (години доби) — записи за день або зміну.</summary>
    public async Task<(byte[] Pdf, string FileName)> PdfAsync(string journalId, DateTime? from, DateTime? to, DateTime? date, int? shiftFromHour, int? shiftToHour)
    {
        var (j, cols, rows, period, shift) = await PrintRowsAsync(journalId, from, to, date, shiftFromHour, shiftToHour, "pdf");
        var pdf = Render(j, cols.Select(c => c.Title).ToArray(), rows, period, shift, date != null);
        return (pdf, $"journal-{j.Code}-{(date ?? DateTime.UtcNow):yyyyMMdd}.pdf");
    }

    /// <summary>Excel паралельного журналу — ті самі графи й позначки, що й у PDF (RN3).</summary>
    public async Task<(byte[] Xlsx, string FileName)> XlsxAsync(string journalId, DateTime? from, DateTime? to, DateTime? date, int? shiftFromHour, int? shiftToHour)
    {
        var (j, cols, rows, period, shift) = await PrintRowsAsync(journalId, from, to, date, shiftFromHour, shiftToHour, "xlsx");
        var table = new ReportTable
        {
            Type = "reg-journal", Title = $"{j.Name} {period}{(shift != null ? ", " + shift : "")}",
            Columns = cols.Select(c => new ReportColumn(c.Key, c.Title)).ToList(),
            Rows = rows.Select(r => cols.Select((c, i) => (c.Key, (object?)r[i])).ToDictionary(x => x.Key, x => x.Item2)).ToList()
        };
        return (WorkReportsService.Xlsx(table), $"journal-{j.Code}-{(date ?? DateTime.UtcNow):yyyyMMdd}.xlsx");
    }

    /// <summary>Рядки друку за період або за день/зміну (date + shiftFrom/shiftTo — години доби); друк пишеться в аудит.</summary>
    private async Task<(LabRegJournal J, List<RegJournalPrintLayout.Column> Cols, List<string[]> Rows, string Period, string? Shift)> PrintRowsAsync(string journalId, DateTime? from, DateTime? to, DateTime? date, int? shiftFromHour, int? shiftToHour, string format)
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
        var items = await q.OrderBy(e => e.PeriodKey).ThenBy(e => e.SequenceValue).ThenBy(e => e.RegisteredAt).ToListAsync();
        var (corrected, numbers) = await CorrectionInfoAsync(items);
        var changes = await ChangesOfAsync(items);
        var layout = RegJournalPrintLayout.ColumnsOf(j);
        var rows = items.Select(e => RegJournalPrintLayout.Row(layout, e, RegJournalPrintLayout.Note(e, corrected, numbers, changes.GetValueOrDefault(e.Id)))).ToList();
        _audit.Log("REG_JOURNAL_PRINTED", "lab_reg_journal", j.Id, null, new { j.Code, period, shift, rows = rows.Count, format });
        await _db.SaveChangesAsync();
        return (j, layout, rows, period, shift);
    }

    private static byte[] Render(LabRegJournal j, string[] cols, List<string[]> rows, string period, string? shift, bool sheet)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        var widths = RegJournalPrintLayout.Widths(j);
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

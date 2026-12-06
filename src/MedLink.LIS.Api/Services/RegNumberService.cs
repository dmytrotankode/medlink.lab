// Реєстраційні номери (RN1): ручний номер, фактичний час (записи після простою), зміна присвоєного номера з історією,
// анулювання, звільнені номери, «почати з номера», попередній перегляд наступного номера й останні номери журналів.
using System.Globalization;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RegManualNumberRequest
{
    public string JournalId { get; set; } = "";
    public string OrderId { get; set; } = "";
    /// <summary>Номер вручну; порожньо — наступний автоматичний.</summary>
    public string? Number { get; set; }
    /// <summary>Фактичний час реєстрації (запис після простою); порожньо — зараз.</summary>
    public DateTime? RegisteredAt { get; set; }
    public string? BackdateReason { get; set; }
    /// <summary>Підтвердження використання звільненого номера.</summary>
    public bool ConfirmFreed { get; set; }
}

public sealed class RegNumberChangeRequest
{
    public string NewNumber { get; set; } = "";
    /// <summary>Поточний номер, який бачив користувач (захист від одночасної зміни).</summary>
    public string? ExpectedNumber { get; set; }
    public string ReasonCode { get; set; } = "";
    public string? ReasonText { get; set; }
    public bool ConfirmFreed { get; set; }
}

public sealed class RegAnnulRequest { public string Reason { get; set; } = ""; }

public sealed class RegStartValueRequest
{
    public string? PeriodKey { get; set; }
    public long StartValue { get; set; }
    public string Reason { get; set; } = "";
}

/// <summary>Номер для журналу в діалозі підтвердження розподілу / новому направленні.</summary>
public sealed class RegNumberInput
{
    public string JournalId { get; set; } = "";
    public string? Number { get; set; }
    public DateTime? RegisteredAt { get; set; }
    public string? BackdateReason { get; set; }
    public bool ConfirmFreed { get; set; }
}

/// <summary>Причини зміни номера (область NUMBER_CHANGE) і запису після простою (BACKDATE).</summary>
public static class RegNumberReasons
{
    public const string PaperSync = "PAPER_SYNC", Duplicate = "DUPLICATE", Typo = "TYPO", Downtime = "DOWNTIME", Other = "OTHER";
    public static readonly (string Code, string Name)[] All =
    {
        (PaperSync, "Звірка з паперовим журналом"), (Duplicate, "Дублікат"), (Typo, "Помилка введення"), (Downtime, "Простій ЛІС / відключення світла"), (Other, "Інше")
    };
    public static string? NameOf(string? code) => All.FirstOrDefault(r => r.Code == code).Name;
}

public sealed class RegNumberService
{
    /// <summary>Запис вважається внесеним після простою, якщо фактичний час раніше за поточний більш ніж на 15 хв.</summary>
    public static readonly TimeSpan BackdateThreshold = TimeSpan.FromMinutes(15);

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public RegNumberService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    private static LisException Problem(int status, string code, string detail) => new(status, status == 422 ? "Помилка перевірки" : "Конфлікт", detail) { Code = code };

    private async Task<LabRegJournal> JournalAsync(string id) =>
        await _db.RegJournals.Include(j => j.Section).FirstOrDefaultAsync(j => (j.Id == id || j.Code == id) && j.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Журнал", id);

    private async Task<LabRegEntry> EntryAsync(string id) =>
        await _db.RegEntries.Include(e => e.Journal).FirstOrDefaultAsync(e => e.Id == id && e.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Запис журналу", id);

    private string Who => _current.IsResolved ? _current.FullName ?? "" : "";

    // ------------------------------------------------------------------ формат номера
    /// <summary>Регулярний вираз маски: {yyyy} {yy} {MM} {dd} {seqN} {dayseqN} {code}; група seq — порядковий номер.</summary>
    public static Regex MaskRegex(LabRegJournal j)
    {
        var mask = j.NumberMask.Replace("{code}", j.Code);
        var sb = new System.Text.StringBuilder("^");
        var tokens = Regex.Split(mask, @"(\{[a-zA-Z]+\d*\})");
        var seqSeen = false;
        foreach (var t in tokens)
        {
            if (t.Length == 0) continue;
            var m = Regex.Match(t, @"^\{(yyyy|yy|MM|dd|seq|dayseq)(\d*)\}$");
            if (!m.Success) { sb.Append(Regex.Escape(t)); continue; }
            var width = m.Groups[2].Value;
            switch (m.Groups[1].Value)
            {
                case "yyyy": sb.Append(@"\d{4}"); break;
                case "yy": case "MM": case "dd": sb.Append(@"\d{2}"); break;
                case "seq":
                    sb.Append(seqSeen ? @"\d+" : string.IsNullOrEmpty(width) ? @"(?<seq>\d+)" : $@"(?<seq>\d{{{width},}})"); seqSeen = true; break;
                default: sb.Append(string.IsNullOrEmpty(width) ? @"\d+" : $@"\d{{{width},}}"); break;
            }
        }
        sb.Append('$');
        return new Regex(sb.ToString(), RegexOptions.CultureInvariant);
    }

    /// <summary>Перевірити ручний номер за форматом журналу; повертає порядковий номер (0 — не розпізнано).</summary>
    public static long ParseManual(LabRegJournal j, string number)
    {
        if (!string.IsNullOrWhiteSpace(j.ManualPattern))
        {
            if (!Regex.IsMatch(number, j.ManualPattern!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                throw Problem(422, "NUMBER_FORMAT", $"Номер «{number}» не відповідає формату ручного номера журналу");
        }
        var m = MaskRegex(j).Match(number);
        if (!m.Success && string.IsNullOrWhiteSpace(j.ManualPattern))
            throw Problem(422, "NUMBER_FORMAT", $"Номер «{number}» не відповідає масці журналу (приклад: {RegistrationJournalEngine.Format(j, DateTime.Now, 1, 1)})");
        return m.Success && m.Groups["seq"].Success && long.TryParse(m.Groups["seq"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>Стан номера в журналі й періоді: FREE — вільний, TAKEN — зайнятий активним записом, FREED — звільнений.</summary>
    public async Task<(string State, LabRegEntry? Owner, DateTime? FreedAt, string? FreedReason)> StateAsync(string journalId, string period, string number, string? exceptEntryId = null)
    {
        var owner = await _db.RegEntries.AsNoTracking().FirstOrDefaultAsync(e => e.JournalId == journalId && e.PeriodKey == period && e.ActiveNumber == number && e.Id != exceptEntryId);
        if (owner != null) return ("TAKEN", owner, null, null);
        var change = await _db.RegNumberChanges.AsNoTracking().Where(c => c.JournalId == journalId && c.OldPeriodKey == period && c.OldNumber == number).OrderByDescending(c => c.ChangedAt).FirstOrDefaultAsync();
        var annulled = await _db.RegEntries.AsNoTracking().Where(e => e.JournalId == journalId && e.PeriodKey == period && e.RegNumber == number && e.Status == RegEntryStatuses.Annulled).OrderByDescending(e => e.AnnulledAt).FirstOrDefaultAsync();
        if (annulled != null && (change == null || annulled.AnnulledAt >= change.ChangedAt)) return ("FREED", annulled, annulled.AnnulledAt, "анульовано: " + annulled.AnnulReason);
        if (change != null)
        {
            var prev = await _db.RegEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == change.EntryId);
            return ("FREED", prev, change.ChangedAt, "номер змінено: " + (RegNumberReasons.NameOf(change.ReasonCode) ?? change.ReasonCode));
        }
        return ("FREE", null, null, null);
    }

    private async Task EnsureNumberAvailableAsync(LabRegJournal j, string period, string number, bool confirmFreed, string? exceptEntryId)
    {
        var (state, owner, freedAt, freedReason) = await StateAsync(j.Id, period, number, exceptEntryId);
        if (state == "TAKEN")
            throw Problem(409, "NUMBER_TAKEN", $"Номер {number} уже зайнятий у журналі «{j.Name}»: направлення {owner?.OrderNumber} {owner?.PatientName}".TrimEnd());
        if (state == "FREED")
        {
            var who = owner?.OrderNumber == null ? "" : $" направленню {owner.OrderNumber}";
            if (j.ReuseFreed == RegReuseFreed.Never)
                throw Problem(409, "NUMBER_FREED", $"Номер {number} раніше належав{who} ({freedReason}); повторне використання звільнених номерів у журналі заборонено");
            if (!confirmFreed)
                throw Problem(409, "NUMBER_FREED", $"Номер {number} раніше належав{who} ({freedReason}, {freedAt?.ToLocalTime():dd.MM}). Використати?");
            _audit.Log("REG_NUMBER_FREED_REUSED", "lab_reg_journal", j.Id, null, new { number, period, previousOrder = owner?.OrderNumber, by = Who });
        }
    }

    // ------------------------------------------------------------------ фактичний час
    private (DateTime At, bool Backdated) ActualTime(LabRegJournal j, DateTime? registeredAt, string? reason)
    {
        var now = DateTime.UtcNow;
        if (registeredAt == null) return (now, false);
        var at = registeredAt.Value.Kind == DateTimeKind.Local ? registeredAt.Value.ToUniversalTime() : DateTime.SpecifyKind(registeredAt.Value, DateTimeKind.Utc);
        if (at > now.AddMinutes(1)) throw Problem(422, "BACKDATE_FUTURE", "Фактичний час реєстрації не може бути пізніше поточного");
        if (at < now.AddHours(-Math.Max(1, j.BackdateMaxHours))) throw Problem(422, "BACKDATE_TOO_OLD", $"Фактичний час не може бути раніше ніж за {j.BackdateMaxHours} год від поточного");
        var backdated = now - at > BackdateThreshold;
        if (backdated && string.IsNullOrWhiteSpace(reason)) throw Problem(422, "REASON_REQUIRED", "Вкажіть причину запису з фактичним часом у минулому");
        return (at, backdated);
    }

    // ------------------------------------------------------------------ ручний запис
    /// <summary>Номер направлення в журналі вручну або автоматично з фактичним часом (POST /reg-entries, діалог розподілу).</summary>
    public async Task<LabRegEntry> AssignAsync(LabRegJournal j, LabOrder order, RegNumberInput input)
    {
        if (!j.IsActive) throw new ConflictException($"Журнал «{j.Name}» неактивний");
        if (!RegJournalKinds.OrderLevel.Contains(j.Kind)) throw ValidationException.Field("journalId", "Номер направлення присвоюється лише в журналах направлень і відділень");
        var existing = await RegistrationJournalEngine.ActiveOrderEntryAsync(_db, j.Id, order.Id, CancellationToken.None);
        if (existing != null) throw Problem(409, "ALREADY_NUMBERED", $"Направлення вже має номер {existing.RegNumber} у журналі «{j.Name}» — змініть номер через «Змінити номер»");
        var sections = await RegistrationJournalEngine.SectionsOfAsync(_db, order.Tests.Select(t => t.TestId), CancellationToken.None);
        var tests = RegistrationJournalEngine.TestsOf(j, order, sections);
        if (tests.Count == 0) throw ValidationException.Field("journalId", $"У направленні немає досліджень журналу «{j.Name}»");
        var (at, backdated) = ActualTime(j, input.RegisteredAt, input.BackdateReason);
        var e = await RegistrationJournalEngine.NewOrderEntryAsync(_db, j, order, tests, at, CancellationToken.None);
        e.ExecutorName = Who; e.RegisteredById = _current.IsResolved ? _current.EmployeeId : null;
        e.IsBackdated = backdated; e.BackdateReason = backdated ? input.BackdateReason!.Trim() : null;
        if (string.IsNullOrWhiteSpace(input.Number))
        {
            var (seq, period, number) = await RegistrationJournalEngine.NextAsync(_db, j, at, CancellationToken.None);
            e.SequenceValue = seq; e.PeriodKey = period; e.RegNumber = number; e.NumberSource = RegNumberSources.Auto;
        }
        else
        {
            if (!j.AllowManual) throw Problem(422, "MANUAL_NOT_ALLOWED", $"У журналі «{j.Name}» ручне введення номера вимкнено");
            var number = input.Number.Trim();
            var seq = ParseManual(j, number);
            var period = RegistrationJournalEngine.PeriodKeyOf(j, at);
            await EnsureNumberAvailableAsync(j, period, number, input.ConfirmFreed, null);
            e.SequenceValue = seq; e.PeriodKey = period; e.RegNumber = number; e.NumberSource = RegNumberSources.Manual;
        }
        e.ActiveNumber = e.RegNumber;
        _db.RegEntries.Add(e);
        if (j.Kind == RegJournalKinds.Section) await RegistrationJournalEngine.ProjectAsync(_db, j, e, CancellationToken.None);
        _audit.Log("REG_NUMBER_ASSIGNED", "lab_reg_entry", e.Id, null, new { journal = j.Code, e.RegNumber, source = e.NumberSource, registeredAt = e.RegisteredAt, recordedAt = e.RecordedAt, order = order.OrderNumber });
        if (backdated) _audit.Log("REG_ENTRY_BACKDATED", "lab_reg_entry", e.Id, null, new { e.RegisteredAt, e.BackdateReason }, e.BackdateReason);
        return e;
    }

    public async Task<object> CreateManualAsync(RegManualNumberRequest r)
    {
        var j = await JournalAsync(r.JournalId);
        var order = await RegistrationJournalEngine.LoadOrderAsync(_db, r.OrderId, CancellationToken.None) ?? throw NotFoundException.For("Направлення", r.OrderId);
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        var e = await AssignAsync(j, order, new RegNumberInput { JournalId = j.Id, Number = r.Number, RegisteredAt = r.RegisteredAt, BackdateReason = r.BackdateReason, ConfirmFreed = r.ConfirmFreed });
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        e.Journal = j;
        return ToDto(e);
    }

    /// <summary>Номери з діалогу розподілу / нового направлення: ручні або з фактичним часом (решта — автоматично за подією журналу).</summary>
    public async Task<List<object>> ApplyInputsAsync(LabOrder order, IEnumerable<RegNumberInput>? inputs)
    {
        var res = new List<object>();
        foreach (var i in inputs ?? Enumerable.Empty<RegNumberInput>())
        {
            if (string.IsNullOrWhiteSpace(i.Number) && i.RegisteredAt == null) continue;
            var j = await JournalAsync(i.JournalId);
            var e = await AssignAsync(j, order, i);
            res.Add(new { journalId = j.Id, journalName = j.Name, number = e.RegNumber, source = e.NumberSource, e.IsBackdated });
        }
        return res;
    }

    // ------------------------------------------------------------------ зміна номера
    public async Task<object> ChangeNumberAsync(string entryId, RegNumberChangeRequest r)
    {
        var e = await EntryAsync(entryId);
        var j = e.Journal!;
        if (e.Status != RegEntryStatuses.Active) throw new ConflictException("Номер анульованого запису змінити не можна");
        if (e.SourceKind == RegEntrySources.Correction) throw new ConflictException("Номер запису-виправлення не змінюється");
        if (!string.IsNullOrWhiteSpace(r.ExpectedNumber) && r.ExpectedNumber.Trim() != e.RegNumber)
            throw Problem(409, "NUMBER_CONFLICT", $"Номер запису вже змінено на {e.RegNumber} — оновіть сторінку");
        var reasonName = RegNumberReasons.NameOf(r.ReasonCode) ?? throw Problem(422, "REASON_REQUIRED", "Оберіть причину зміни номера");
        if (r.ReasonCode == RegNumberReasons.Other && string.IsNullOrWhiteSpace(r.ReasonText)) throw Problem(422, "REASON_REQUIRED", "Для причини «Інше» вкажіть пояснення");
        var number = (r.NewNumber ?? "").Trim();
        if (number.Length == 0) throw Problem(422, "NUMBER_FORMAT", "Вкажіть новий номер");
        if (number == e.RegNumber) throw Problem(422, "NUMBER_FORMAT", "Новий номер збігається з поточним");
        var seq = ParseManual(j, number);
        await EnsureNumberAvailableAsync(j, e.PeriodKey, number, r.ConfirmFreed, e.Id);
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        var change = new LabRegNumberChange
        {
            EntryId = e.Id, JournalId = j.Id, OldNumber = e.RegNumber, NewNumber = number, OldPeriodKey = e.PeriodKey, NewPeriodKey = e.PeriodKey,
            ReasonCode = r.ReasonCode, ReasonText = string.IsNullOrWhiteSpace(r.ReasonText) ? null : r.ReasonText.Trim(),
            ChangedById = _current.IsResolved ? _current.EmployeeId : null, ChangedByName = Who, ChangedAt = DateTime.UtcNow
        };
        _db.RegNumberChanges.Add(change);
        var old = e.RegNumber;
        e.RegNumber = number; e.ActiveNumber = number; e.SequenceValue = seq; e.NumberChanged = true;
        foreach (var row in await _db.JournalEntries.Where(x => x.RegEntryId == e.Id).ToListAsync()) { row.JournalNumber = number; row.SequenceValue = seq; }
        _audit.Log("REG_NUMBER_CHANGED", "lab_reg_entry", e.Id, new { number = old }, new { number, reason = reasonName, r.ReasonText, by = Who }, $"{reasonName}{(string.IsNullOrWhiteSpace(r.ReasonText) ? "" : ": " + r.ReasonText.Trim())}");
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return ToDto(e);
    }

    public async Task<List<object>> HistoryAsync(string entryId)
    {
        var e = await EntryAsync(entryId);
        var items = await _db.RegNumberChanges.AsNoTracking().Where(c => c.EntryId == e.Id).OrderBy(c => c.ChangedAt).ToListAsync();
        return items.Select(c => (object)new
        {
            c.Id, c.OldNumber, c.NewNumber, c.ReasonCode, reasonName = RegNumberReasons.NameOf(c.ReasonCode), c.ReasonText, c.ChangedById, c.ChangedByName, c.ChangedAt
        }).ToList();
    }

    // ------------------------------------------------------------------ анулювання
    public async Task<object> AnnulAsync(string entryId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3) throw Problem(422, "REASON_REQUIRED", "Вкажіть причину анулювання");
        var e = await EntryAsync(entryId);
        if (e.Status != RegEntryStatuses.Active) throw new ConflictException("Запис уже анульовано");
        Annul(e, reason.Trim());
        foreach (var row in await _db.JournalEntries.Where(x => x.RegEntryId == e.Id).ToListAsync()) { row.Status = "CANCELLED"; row.StatusReason = reason.Trim(); }
        await _db.SaveChangesAsync();
        return ToDto(e);
    }

    private void Annul(LabRegEntry e, string reason)
    {
        e.Status = RegEntryStatuses.Annulled; e.ActiveNumber = null; e.AnnulReason = reason; e.AnnulledAt = DateTime.UtcNow; e.AnnulledById = _current.IsResolved ? _current.EmployeeId : null;
        _audit.Log("REG_ENTRY_ANNULLED", "lab_reg_entry", e.Id, new { e.RegNumber }, new { status = e.Status, reason }, reason);
    }

    /// <summary>Направлення скасовано / відхилено: номери анулюються (рядки лишаються в друку з причиною), номер звільняється.</summary>
    public static async Task AnnulForOrderAsync(LisDbContext db, IAuditService audit, string orderId, string reason, string? byId)
    {
        var items = await db.RegEntries.Where(e => e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.Status == RegEntryStatuses.Active).ToListAsync();
        foreach (var e in items)
        {
            e.Status = RegEntryStatuses.Annulled; e.ActiveNumber = null; e.AnnulReason = reason; e.AnnulledAt = DateTime.UtcNow; e.AnnulledById = byId;
            audit.Log("REG_ENTRY_ANNULLED", "lab_reg_entry", e.Id, new { e.RegNumber }, new { status = e.Status, reason }, reason);
        }
    }

    // ------------------------------------------------------------------ лічильник
    public async Task<object> NextNumberAsync(string journalId, DateTime? at)
    {
        var j = await JournalAsync(journalId);
        var p = await PreviewAsync(j, at ?? DateTime.UtcNow);
        return new { journalId = j.Id, periodKey = p.Period, currentSequence = p.Current, nextSequence = p.Seq, nextNumber = p.Number, lastNumber = p.Last };
    }

    /// <summary>Попередній перегляд наступного номера без зміни лічильника: зайняті номери пропускаються так само, як у генераторі.</summary>
    private async Task<(string Period, long Current, long Seq, string Number, string? Last)> PreviewAsync(LabRegJournal j, DateTime when)
    {
        var period = RegistrationJournalEngine.PeriodKeyOf(j, when);
        var cur = await NumeratorService.CurrentSequenceAsync(_db, RegistrationJournalEngine.SequenceKey(j.Id), period);
        var seq = cur + 1;
        var number = RegistrationJournalEngine.Format(j, when, seq, 1);
        for (var guard = 0; guard < 1000 && await RegistrationJournalEngine.IsUsedAsync(_db, j.Id, period, number, CancellationToken.None); guard++)
            number = RegistrationJournalEngine.Format(j, when, ++seq, 1);
        var last = await LastActiveAsync(j.Id, period);
        return (period, cur, seq, number, last?.RegNumber);
    }

    private Task<LabRegEntry?> LastActiveAsync(string journalId, string period) =>
        _db.RegEntries.AsNoTracking().Where(e => e.JournalId == journalId && e.PeriodKey == period && e.Status == RegEntryStatuses.Active && e.SourceKind != RegEntrySources.Correction)
            .OrderByDescending(e => e.SequenceValue).ThenByDescending(e => e.RegisteredAt).FirstOrDefaultAsync();

    public async Task<object> StartValueAsync(string journalId, RegStartValueRequest r)
    {
        var j = await JournalAsync(journalId);
        if (r.StartValue < 1) throw ValidationException.Field("startValue", "Перший номер має бути не менше 1");
        if (string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Trim().Length < 3) throw Problem(422, "REASON_REQUIRED", "Вкажіть причину");
        var period = string.IsNullOrWhiteSpace(r.PeriodKey) ? RegistrationJournalEngine.PeriodKeyOf(j, DateTime.UtcNow) : r.PeriodKey.Trim();
        var maxUsed = await _db.RegEntries.AsNoTracking().Where(e => e.JournalId == j.Id && e.PeriodKey == period).MaxAsync(e => (long?)e.SequenceValue) ?? 0;
        if (maxUsed >= r.StartValue) throw Problem(409, "START_BELOW_USED", $"У періоді {period} уже є номер з порядковим значенням {maxUsed} — почати можна з {maxUsed + 1} або більшого");
        await RegistrationJournalEngine.SetSequenceAsync(_db, RegistrationJournalEngine.SequenceKey(j.Id), period, r.StartValue - 1, false, CancellationToken.None);
        _audit.Log("REG_START_VALUE_SET", "lab_reg_journal", j.Id, null, new { period, r.StartValue, by = Who }, r.Reason.Trim());
        await _db.SaveChangesAsync();
        return await NextNumberAsync(j.Id, null);
    }

    public async Task<List<object>> LastNumbersAsync()
    {
        var journals = await _db.RegJournals.AsNoTracking().Where(j => j.IsActive && j.RecordState != RecordStates.Deleted && RegJournalKinds.OrderLevel.Contains(j.Kind)).OrderBy(j => j.Name).ToListAsync();
        var res = new List<object>();
        foreach (var j in journals)
        {
            var p = await PreviewAsync(j, DateTime.UtcNow);
            res.Add(new { journalId = j.Id, j.Name, j.Kind, periodKey = p.Period, lastNumber = p.Last, nextNumber = p.Number, nextSequence = p.Seq });
        }
        return res;
    }

    public async Task<List<object>> FreedNumbersAsync(string journalId, string? periodKey)
    {
        var j = await JournalAsync(journalId);
        var period = string.IsNullOrWhiteSpace(periodKey) ? RegistrationJournalEngine.PeriodKeyOf(j, DateTime.UtcNow) : periodKey.Trim();
        var changes = await _db.RegNumberChanges.AsNoTracking().Include(c => c.Entry).Where(c => c.JournalId == j.Id && c.OldPeriodKey == period).ToListAsync();
        var annulled = await _db.RegEntries.AsNoTracking().Where(e => e.JournalId == j.Id && e.PeriodKey == period && e.Status == RegEntryStatuses.Annulled).ToListAsync();
        var active = (await _db.RegEntries.AsNoTracking().Where(e => e.JournalId == j.Id && e.PeriodKey == period && e.ActiveNumber != null).Select(e => e.ActiveNumber!).ToListAsync()).ToHashSet();
        var items = changes.Select(c => new { number = c.OldNumber, at = c.ChangedAt, reason = "номер змінено: " + (RegNumberReasons.NameOf(c.ReasonCode) ?? c.ReasonCode), orderNumber = c.Entry?.OrderNumber })
            .Concat(annulled.Select(e => new { number = e.RegNumber, at = e.AnnulledAt ?? e.RegisteredAt, reason = "анульовано: " + e.AnnulReason, orderNumber = e.OrderNumber }))
            .Where(x => !active.Contains(x.number)).GroupBy(x => x.number).Select(g => g.OrderByDescending(x => x.at).First()).OrderBy(x => x.number, StringComparer.Ordinal);
        return items.Select(x => (object)x).ToList();
    }

    public async Task<object> CheckAsync(string journalId, string number, DateTime? at, string? exceptEntryId)
    {
        var j = await JournalAsync(journalId);
        var period = exceptEntryId != null ? (await EntryAsync(exceptEntryId)).PeriodKey : RegistrationJournalEngine.PeriodKeyOf(j, at ?? DateTime.UtcNow);
        string? formatError = null;
        try { ParseManual(j, number.Trim()); } catch (LisException ex) { formatError = ex.Message; }
        var (state, owner, freedAt, reason) = await StateAsync(j.Id, period, number.Trim(), exceptEntryId);
        return new { number = number.Trim(), periodKey = period, state = formatError != null ? "FORMAT" : state, formatError, ownerOrderNumber = owner?.OrderNumber, ownerPatientName = state == "TAKEN" ? owner?.PatientName : null, freedAt, freedReason = reason, reuseFreed = j.ReuseFreed };
    }

    /// <summary>Журнали, у які потрапляє направлення: присвоєний номер або наступний автоматичний (для блоку «Реєстраційні номери» в діалозі розподілу).</summary>
    public async Task<List<object>> ForOrderAsync(LabOrder order)
    {
        var journals = await _db.RegJournals.AsNoTracking().Where(j => j.IsActive && j.RecordState != RecordStates.Deleted && RegJournalKinds.OrderLevel.Contains(j.Kind)).OrderBy(j => j.Name).ToListAsync();
        if (journals.Count == 0) return new();
        var sections = await RegistrationJournalEngine.SectionsOfAsync(_db, order.Tests.Select(t => t.TestId), CancellationToken.None);
        var res = new List<object>();
        foreach (var j in journals.Where(j => RegistrationJournalEngine.TestsOf(j, order, sections).Count > 0))
        {
            var e = await RegistrationJournalEngine.ActiveOrderEntryAsync(_db, j.Id, order.Id, CancellationToken.None);
            var next = e == null ? (await PreviewAsync(j, DateTime.UtcNow)).Number : null;
            res.Add(new { journalId = j.Id, journalName = j.Name, j.Kind, j.AssignOn, j.AllowManual, entryId = e?.Id, number = e?.RegNumber, source = e?.NumberSource, nextNumber = next });
        }
        return res;
    }

    public static object ToDto(LabRegEntry e) => new
    {
        e.Id, e.JournalId, journalName = e.Journal?.Name, e.RegNumber, e.SequenceValue, e.PeriodKey, e.RegisteredAt, e.RecordedAt, e.Status, e.NumberSource, e.IsBackdated, e.BackdateReason,
        e.NumberChanged, e.AnnulReason, e.AnnulledAt, e.OrderId, e.OrderNumber, e.PatientName
    };

    public static List<object> Reasons() => RegNumberReasons.All.Select(r => (object)new { code = r.Code, name = r.Name }).ToList();
}

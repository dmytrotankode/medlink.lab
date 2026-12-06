// Друк паралельного журналу (RN3): налаштовувані графи журналу, позначки рядків (вручну, після простою, номер змінено, анульовано).
using System.Globalization;
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Services;

public static class RegJournalPrintLayout
{
    public sealed record Column(string Key, string Title, float Width, Func<LabRegEntry, string> Value);

    private static string Dt(DateTime? d) => d == null ? "" : d.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    private static Column C(string key, string title, float w, Func<LabRegEntry, string?> v) => new(key, title, w, e => v(e) ?? "");

    /// <summary>Усі графи виду журналу (ключ, назва, відносна ширина).</summary>
    public static List<Column> Available(string kind) => kind switch
    {
        RegJournalKinds.SectionResults => new List<Column>
        {
            C("regNumber", "Реєстр. №", 1.1f, e => e.RegNumber), C("registeredAt", "Дата, час", 1.5f, e => Dt(e.RegisteredAt)), C("orderNumber", "№ замовлення", 1.3f, e => e.OrderNumber),
            C("barcode", "Штрихкод", 1.4f, e => e.Barcodes), C("patient", "ПІБ пацієнта", 2.4f, e => e.PatientName), C("tests", "Дослідження", 2f, e => e.TestsText),
            C("results", "Результат", 3.2f, e => e.ResultsText), C("executor", "Виконавець", 1.7f, e => e.ExecutorName), C("note", "Примітка", 2.4f, _ => ""),
            C("recordedAt", "Внесено", 1.5f, e => Dt(e.RecordedAt))
        },
        RegJournalKinds.Qc => new List<Column>
        {
            C("regNumber", "Реєстр. №", 1.1f, e => e.RegNumber), C("registeredAt", "Дата, час", 1.5f, e => Dt(e.RegisteredAt)), C("analyzer", "Прилад", 1.8f, e => e.Origin),
            C("material", "Контрольний матеріал, лот", 2.2f, e => e.Barcodes), C("tests", "Показник", 1.2f, e => e.TestsText), C("results", "Результат контролю", 3.6f, e => e.ResultsText),
            C("executor", "Виконавець", 1.7f, e => e.ExecutorName), C("note", "Примітка", 2.4f, _ => "")
        },
        RegJournalKinds.Section => new List<Column>
        {
            C("regNumber", "Реєстр. №", 1.1f, e => e.RegNumber), C("registeredAt", "Дата, час", 1.4f, e => Dt(e.RegisteredAt)), C("orderNumber", "№ направлення", 1.3f, e => e.OrderNumber),
            C("barcode", "Штрихкод", 1.4f, e => e.Barcodes), C("patient", "ПІБ пацієнта", 2.3f, e => e.PatientName), C("biomaterial", "Біоматеріал", 1.4f, e => e.Biomaterial),
            C("origin", "Відділення, лікар", 1.8f, e => e.Origin), C("tests", "Дослідження", 3f, e => e.TestsText), C("executor", "Виконавець", 1.6f, e => e.ExecutorName),
            C("note", "Примітка", 2.3f, _ => ""), C("recordedAt", "Внесено", 1.4f, e => Dt(e.RecordedAt))
        },
        _ => new List<Column>
        {
            C("regNumber", "Реєстр. №", 1.1f, e => e.RegNumber), C("registeredAt", "Дата, час надходження", 1.5f, e => Dt(e.RegisteredAt)), C("orderNumber", "№ замовлення", 1.3f, e => e.OrderNumber),
            C("barcode", "Штрихкод проби", 1.4f, e => e.Barcodes), C("patient", "ПІБ пацієнта", 2.4f, e => e.PatientName), C("biomaterial", "Біоматеріал", 1.4f, e => e.Biomaterial),
            C("origin", "Звідки направлено", 2f, e => e.Origin), C("tests", "Дослідження", 3.2f, e => e.TestsText), C("executor", "Реєстратор", 1.7f, e => e.ExecutorName),
            C("note", "Примітка", 2.4f, _ => ""), C("recordedAt", "Внесено", 1.5f, e => Dt(e.RecordedAt))
        }
    };

    /// <summary>Типовий набір граф: усі, крім «Внесено» (час внесення стоїть у примітці для записів після простою).</summary>
    public static List<Column> ColumnsOf(LabRegJournal j)
    {
        var all = Available(j.Kind);
        if (!string.IsNullOrWhiteSpace(j.PrintColumnsJson))
        {
            try
            {
                var keys = System.Text.Json.JsonSerializer.Deserialize<List<string>>(j.PrintColumnsJson!) ?? new();
                var picked = keys.Select(k => all.FirstOrDefault(c => c.Key == k)).Where(c => c != null).Select(c => c!).ToList();
                if (picked.Count > 0) return picked;
            }
            catch (System.Text.Json.JsonException) { /* некоректне налаштування — типовий набір */ }
        }
        return all.Where(c => c.Key != "recordedAt").ToList();
    }

    public static float[] Widths(LabRegJournal j) => ColumnsOf(j).Select(c => c.Width).ToArray();

    public static string[] Row(List<Column> cols, LabRegEntry e, string note) =>
        cols.Select(c => c.Key == "note" ? note : c.Key == "regNumber" && e.Status == RegEntryStatuses.Annulled ? e.RegNumber + " (анульовано)" : c.Value(e)).ToArray();

    /// <summary>Примітка рядка: виправлення, номер змінено (було, коли, хто, причина), вручну, після простою, анульовано.</summary>
    public static string Note(LabRegEntry e, HashSet<string> corrected, Dictionary<string, string> numbers, List<LabRegNumberChange>? changes)
    {
        var note = new List<string>();
        if (e.Status == RegEntryStatuses.Annulled) note.Add($"анульовано: {e.AnnulReason}");
        if (e.CorrectsEntryId != null) note.Add($"Виправлення запису № {numbers.GetValueOrDefault(e.CorrectsEntryId)}: {e.CorrectionReason}");
        if (corrected.Contains(e.Id)) note.Add("виправлено наступним записом");
        foreach (var c in changes ?? new())
            note.Add($"номер змінено з {c.OldNumber} ({c.ChangedAt.ToLocalTime():dd.MM}, {c.ChangedByName}, {(RegNumberReasons.NameOf(c.ReasonCode) ?? c.ReasonCode).ToLowerInvariant()}{(string.IsNullOrWhiteSpace(c.ReasonText) ? "" : ": " + c.ReasonText)})");
        if (e.NumberSource == RegNumberSources.Manual) note.Add("номер внесено вручну");
        if (e.NumberSource == RegNumberSources.AutoOnResult) note.Add("присвоєно при результаті");
        if (e.IsBackdated) note.Add($"внесено {Dt(e.RecordedAt)}{(string.IsNullOrWhiteSpace(e.BackdateReason) ? "" : ", " + e.BackdateReason)}");
        if (!string.IsNullOrWhiteSpace(e.Note)) note.Add(e.Note!);
        return string.Join("; ", note);
    }
}

// Холодовий ланцюг на рівні пробірки (FR-LOG-002): порушення з маніфесту чи контейнера (температура відправлення/прийому поза
// коридором) позначає кожну прийняту пробірку; лаборант може позначити (з поясненням) або зняти (з причиною) порушення вручну.
// Прийом і автоверифікацію воно не блокує — лише попереджає в пробі й рядках worklist (як у лінії feedback: Full_happy_path
// після маніфесту з порушенням очікує автоверифікацію нормального результату); придатність проби оцінює лаборант.
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Services;

public static class SampleColdChain
{
    public const string Warning = "Порушення холодового ланцюга";

    /// <summary>Позначає пробірку: прапорець, температура прийому (якщо відома) і пояснення джерела.</summary>
    public static void Mark(LabOrderSample s, double? temperatureC, string note)
    {
        s.IsColdChainViolated = true;
        if (temperatureC.HasValue) s.ReceiptTemperatureC = temperatureC;
        s.ColdChainNote = note.Length > 256 ? note[..256] : note;
    }

    /// <summary>Знімає позначку (нова пробірка після заміни або ручне зняття з причиною).</summary>
    public static void Clear(LabOrderSample s)
    {
        s.IsColdChainViolated = false;
        s.ReceiptTemperatureC = null;
        s.ColdChainNote = null;
    }

    /// <summary>Пояснення для пробірки маніфесту: номер, температури, коридор.</summary>
    public static string ManifestNote(LabSampleLogistics m, double min, double max) =>
        $"Маніфест {m.ManifestNumber}: відправка {Fmt(m.TemperatureDispatch)}, прийом {Fmt(m.TemperatureReceipt)} (коридор {min:0.#}..{max:0.#} °C)";

    /// <summary>Постійні попередження проби: холодовий ланцюг і дефекти якості матеріалу — у пробі й рядку worklist.</summary>
    public static List<string> Warnings(LabOrderSample? s)
    {
        var w = new List<string>();
        if (s == null) return w;
        if (s.IsColdChainViolated) w.Add(string.IsNullOrWhiteSpace(s.ColdChainNote) ? $"{Warning} — оцініть придатність проби" : $"{Warning}: {s.ColdChainNote}");
        if (s.IsHemolyzed) w.Add("Гемоліз");
        if (s.IsLipemic) w.Add("Ліпемія");
        if (s.IsIcteric) w.Add("Іктеричність");
        if (s.IsClotted) w.Add("Згусток");
        if (s.IsInsufficientVolume) w.Add("Недостатній об'єм");
        return w;
    }

    private static string Fmt(double? t) => t.HasValue ? $"{t.Value:0.#} °C" : "—";
}

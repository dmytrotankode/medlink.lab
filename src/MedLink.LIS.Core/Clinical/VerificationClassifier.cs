// =============================================================================
// MedLink LIS 4.0 — фіксовані правила верифікації Ф1–Ф13 (не налаштовуються)
// Одне джерело правди для попередньої перевірки (OK / ATTENTION), групових дій і верифікації направлення.
// Категорії: CLEAN — групою без умов; CONFIRM — групою лише з явним переліком (переглянуто);
// SINGLE — лише поштучно (а для критичного — з коментарем лікаря).
// =============================================================================
namespace MedLink.LIS.Core.Clinical;

public static class VerifyGroupKinds
{
    public const string Clean = "CLEAN", Confirm = "CONFIRM", Single = "SINGLE";
}

/// <summary>Джерело значення результату.</summary>
public static class ResultSources
{
    public const string Instrument = "INSTRUMENT", Manual = "MANUAL", Correction = "CORRECTION", Calculated = "CALCULATED", Linked = "LINKED";
}

public sealed class VerificationInput
{
    public bool HasValue { get; init; } = true;
    public string Flag { get; init; } = ResultFlags.Normal;
    /// <summary>INSTRUMENT | MANUAL | CORRECTION | CALCULATED | LINKED.</summary>
    public string? Source { get; init; }
    public bool IsCorrected { get; init; }
    /// <summary>Тип результату довідника (REPORT / TEXT — описові висновки) або є текст висновку.</summary>
    public bool IsReport { get; init; }
    public string? AnalyzerFlags { get; init; }
    public string? SampleQualityDefect { get; init; }
    public bool HasActiveLockout { get; init; }
    /// <summary>Попередження калібрування / ВКЯ не виконано (текст причини).</summary>
    public string? QcOrCalibrationProblem { get; init; }
    public bool DeltaAlert { get; init; }
    public string? ImplausibleReason { get; init; }
    public bool OutOfLinearity { get; init; }
    public bool Diluted { get; init; }
    public bool CalculatedInputsUnverified { get; init; }
    public bool AttemptsDivergent { get; init; }
    public bool RequiresManualVerification { get; init; }
    public string? ManualVerificationReason { get; init; }
    public bool ReflexParentUnverified { get; init; }
}

public sealed record VerificationRuleHit(string Rule, string Kind, string Reason);

public sealed class VerificationClassification
{
    public List<VerificationRuleHit> Hits { get; init; } = new();
    /// <summary>Найсуворіша категорія: SINGLE &gt; CONFIRM &gt; CLEAN.</summary>
    public string Kind => Hits.Any(h => h.Kind == VerifyGroupKinds.Single) ? VerifyGroupKinds.Single
        : Hits.Count > 0 ? VerifyGroupKinds.Confirm : VerifyGroupKinds.Clean;
    public bool IsClean => Hits.Count == 0;
    public bool IsCritical { get; init; }
    public IEnumerable<string> Reasons => Hits.Select(h => h.Reason);
    public string Summary => string.Join("; ", Reasons);
}

public static class VerificationClassifier
{
    /// <summary>Перелік фіксованих правил (для довідки в налаштуваннях).</summary>
    public static readonly IReadOnlyList<(string Rule, string Title, string Kind)> Rules = new[]
    {
        ("F1", "Значення введено вручну", VerifyGroupKinds.Confirm),
        ("F2", "Значення приладу виправлено вручну або прив'язано людиною", VerifyGroupKinds.Single),
        ("F3", "Висновок: цитологія, гістологія, морфологія, описовий результат", VerifyGroupKinds.Single),
        ("F4", "Критичне значення", VerifyGroupKinds.Single),
        ("F5", "Прапорці приладу", VerifyGroupKinds.Single),
        ("F6", "Дефект проби", VerifyGroupKinds.Single),
        ("F7", "ВКЯ не пройдено або калібрування прострочене", VerifyGroupKinds.Single),
        ("F8", "Різка зміна, неправдоподібне значення, поза лінійністю, розведення", VerifyGroupKinds.Single),
        ("F9", "Розрахунковий показник з неверифікованими вхідними", VerifyGroupKinds.Single),
        ("F10", "Спроби вимірювання розходяться", VerifyGroupKinds.Single),
        ("F11", "Тест вимагає ручної верифікації", VerifyGroupKinds.Single),
        ("F12", "Reflex-показник до перегляду основного", VerifyGroupKinds.Confirm),
        ("F13", "Значення поза нормою", VerifyGroupKinds.Confirm),
    };

    /// <param name="manualInGroup">verify_manual_in_group: CONFIRM — Ф1 групою з підтвердженням; SINGLE — лише поштучно.</param>
    /// <param name="abnormalInGroup">verify_abnormal_in_group: CONFIRM — Ф13 групою з підтвердженням; SINGLE — лише поштучно.</param>
    public static VerificationClassification Classify(VerificationInput i, string manualInGroup = GroupPolicies.Confirm, string abnormalInGroup = GroupPolicies.Confirm)
    {
        var hits = new List<VerificationRuleHit>();
        void Add(string rule, string kind, string reason) => hits.Add(new VerificationRuleHit(rule, kind, reason));
        var manualKind = GroupPolicies.Normalize(manualInGroup) == GroupPolicies.Single ? VerifyGroupKinds.Single : VerifyGroupKinds.Confirm;
        var abnormalKind = GroupPolicies.Normalize(abnormalInGroup) == GroupPolicies.Single ? VerifyGroupKinds.Single : VerifyGroupKinds.Confirm;

        if (!i.HasValue) Add("F0", VerifyGroupKinds.Single, "Результат порожній");
        if (i.Source == ResultSources.Manual) Add("F1", manualKind, "Значення введено вручну");
        if (i.IsCorrected || i.Source is ResultSources.Correction or ResultSources.Linked)
            Add("F2", VerifyGroupKinds.Single, i.Source == ResultSources.Linked ? "Результат прив'язано вручну" : "Значення приладу виправлено вручну");
        if (i.IsReport) Add("F3", VerifyGroupKinds.Single, "Висновок верифікується лише поштучно");
        var critical = ResultFlags.IsCritical(i.Flag);
        if (critical) Add("F4", VerifyGroupKinds.Single, "Критичне значення");
        if (!AutoVerificationEngine.AnalyzerFlagsAreClean(i.AnalyzerFlags)) Add("F5", VerifyGroupKinds.Single, $"Прапорці аналізатора: {i.AnalyzerFlags}");
        if (!string.IsNullOrWhiteSpace(i.SampleQualityDefect)) Add("F6", VerifyGroupKinds.Single, $"Якість проби: {i.SampleQualityDefect}");
        if (i.HasActiveLockout) Add("F7", VerifyGroupKinds.Single, "Аналізатор заблоковано контролем якості");
        else if (!string.IsNullOrWhiteSpace(i.QcOrCalibrationProblem)) Add("F7", VerifyGroupKinds.Single, i.QcOrCalibrationProblem!);
        if (i.DeltaAlert) Add("F8", VerifyGroupKinds.Single, "Різка зміна відносно попереднього результату");
        if (!string.IsNullOrWhiteSpace(i.ImplausibleReason)) Add("F8", VerifyGroupKinds.Single, i.ImplausibleReason!);
        if (i.OutOfLinearity) Add("F8", VerifyGroupKinds.Single, "Значення поза лінійністю приладу");
        if (i.Diluted) Add("F8", VerifyGroupKinds.Single, "Проба розведена");
        if (i.CalculatedInputsUnverified) Add("F9", VerifyGroupKinds.Single, "Вхідні показники розрахунку не верифіковано");
        if (i.AttemptsDivergent) Add("F10", VerifyGroupKinds.Single, "Спроби вимірювання розходяться");
        if (i.RequiresManualVerification)
            Add("F11", VerifyGroupKinds.Single, string.IsNullOrWhiteSpace(i.ManualVerificationReason) ? "Тест вимагає ручної верифікації" : i.ManualVerificationReason!);
        if (i.ReflexParentUnverified) Add("F12", VerifyGroupKinds.Confirm, "Основний показник reflex-тесту ще не переглянуто");
        if (!critical && i.HasValue && i.Flag is ResultFlags.Low or ResultFlags.High or ResultFlags.Abnormal)
            Add("F13", abnormalKind, "Поза нормою" + (i.Flag switch { ResultFlags.Low => " (нижче)", ResultFlags.High => " (вище)", _ => "" }));
        return new VerificationClassification { Hits = hits, IsCritical = critical };
    }
}

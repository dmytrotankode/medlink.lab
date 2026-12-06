// Політика верифікації в конвеєрі результатів (рішення 1 і 2 наради з ХОКЛ 04.12.2026):
// попередня перевірка (PRECHECK), фіксовані правила Ф1–Ф13, верифікація направлення однією дією, критичні значення без блокування.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class ResultPipelineService
{
    private LabSettings? _lab;
    /// <summary>Спосіб верифікації для наступного виклику VerifyAsync (групові дії); null — поштучно.</summary>
    private string? _pendingVerifyMode;

    private async Task<LabSettings> LabAsync() => _lab ??= await _db.LabSettingsAsync() ?? new LabSettings();

    /// <summary>Фіксовані правила, яких не перевіряє AutoVerificationEngine: Ф1 (ручне значення), Ф2 (виправлене), Ф3 (висновок).</summary>
    private static List<string> FixedRuleReasons(LabOrderTest test, LabTestResult r)
    {
        var reasons = new List<string>();
        if (!r.IsCalculated && r.RawMessageId == null) reasons.Add("Значення введено вручну");
        if (r.IsCorrected) reasons.Add("Значення приладу виправлено вручну");
        if (test.Test?.ResultType == "REPORT" || !string.IsNullOrWhiteSpace(r.ReportText)) reasons.Add("Висновок верифікується лише поштучно");
        return reasons;
    }

    /// <summary>
    /// Рішення політики для результату: позначка попередньої перевірки (OK / ATTENTION / null у OFF) і чи дозволено AUTO_VERIFIED
    /// (лише в ефективному FULL і без жодного фіксованого правила).
    /// </summary>
    private async Task<bool> ApplyPolicyAsync(LabOrderTest test, LabTestResult r, AutoVerificationDecision decision, DateTime now)
    {
        var mode = VerificationPolicyService.EffectiveMode(await LabAsync());
        var extra = FixedRuleReasons(test, r);
        var clean = decision.Approved && extra.Count == 0;
        var reasons = decision.BlockReasons.Concat(extra).Distinct().ToList();
        var text = string.Join("; ", reasons);
        r.AutoVerifyBlockReason = clean ? null : text.Length > 500 ? text[..497] + "..." : text;
        r.PrecheckStatus = VerificationPolicy.PrecheckStatus(mode, clean);
        r.PrecheckAt = r.PrecheckStatus == null ? null : now;
        var auto = VerificationPolicy.MayAutoVerify(mode, clean);
        r.IsAutoVerified = auto;
        if (auto) r.VerificationMode = VerificationModes.AutoRules;
        return auto;
    }

    /// <summary>Категорія показника для групових дій (CLEAN / CONFIRM / SINGLE) за фіксованими правилами.</summary>
    private async Task<VerificationClassification> ClassifyAsync(LabOrderTest t)
    {
        var lab = await LabAsync();
        var r = t.Result!;
        var source = r.IsCalculated ? ResultSources.Calculated : r.IsCorrected ? ResultSources.Correction : r.RawMessageId == null ? ResultSources.Manual : ResultSources.Instrument;
        return VerificationClassifier.Classify(new VerificationInput
        {
            HasValue = r.NumericValue.HasValue || !string.IsNullOrEmpty(r.StringValue) || !string.IsNullOrWhiteSpace(r.ReportText),
            Flag = r.Flag, Source = source, IsCorrected = r.IsCorrected,
            IsReport = t.Test?.ResultType == "REPORT" || !string.IsNullOrWhiteSpace(r.ReportText),
            AnalyzerFlags = r.AnalyzerFlags, SampleQualityDefect = SampleQualityDefects(t.Sample),
            HasActiveLockout = await IsLockedOutAsync(r.AnalyzerId ?? t.AssignedAnalyzerId, t.TestCode),
            DeltaAlert = r.DeltaAlert, OutOfLinearity = r.OutOfLinearity,
            CalculatedInputsUnverified = r.IsCalculated && UnverifiedInputCodes(t.Order!, t, r.CalcInputsJson).Count > 0,
            RequiresManualVerification = t.Test?.RequiresManualVerification == true || (r.PerformerId ?? t.PerformerId) != null
        }, lab.VerifyManualInGroup, lab.VerifyAbnormalInGroup);
    }

    /// <summary>Перевірки політики перед людською верифікацією: самоверифікація, виправлене тим, хто виправив, критичне значення.</summary>
    private async Task EnsureVerifyPolicyAsync(LabOrderTest test, LabTestResult result, VerifyRequest req)
    {
        var lab = await LabAsync();
        var me = _current.EmployeeId;
        if (!string.IsNullOrEmpty(me) && result.EnteredById == me)
        {
            if (result.IsCorrected && lab.VerifyOwnCorrection == "FORBID")
                throw new LisException(403, ApiText.Errors.ConflictTitle, $"Виправлене значення {test.TestCode} верифікує інший працівник") { Code = "OWN_CORRECTION_FORBIDDEN" };
            if (lab.VerifySelfPolicy == "FORBID")
                throw new LisException(403, ApiText.Errors.ConflictTitle, $"Результат {test.TestCode} ввели ви: верифікує інший працівник") { Code = "SELF_VERIFICATION_FORBIDDEN" };
        }
        if (!ResultFlags.IsCritical(result.Flag)) return;
        if (lab.CriticalRequireDoctorComment && string.IsNullOrWhiteSpace(req.Comment))
            throw ValidationException.Field("comment", $"Критичне значення {test.TestCode} ({result.Flag}): коментар лікаря обов'язковий");
        if (CriticalNoticePolicy.VerifyRequiresNotice(lab.CriticalNotifyMode) && !await ProgressiveReleaseService.HasConfirmedPanicCallAsync(_db, result.Id))
            throw new ConflictException($"Верифікація критичного значення ({test.TestCode}) можлива після запису сповіщення лікаря: вкажіть спосіб, кому і коли повідомлено.")
            { Code = "CRITICAL_NOTICE_REQUIRED" };
    }

    /// <summary>
    /// «Верифікувати направлення» однією дією. Сервер класифікує все сам: CLEAN — без умов; CONFIRM — лише позначене «переглянуто»;
    /// SINGLE — лише переглянуте, а критичне — ще й з коментарем. Якщо чогось бракує — 409 REVIEW_REQUIRED, нічого не змінено.
    /// </summary>
    public async Task<object> VerifyOrderAsync(string orderId, VerifyOrderRequest req)
    {
        var lab = await LabAsync();
        var tests = await RowQuery().Where(t => t.OrderId == orderId).ToListAsync();
        if (tests.Count == 0) throw NotFoundException.For("Направлення", orderId);
        var items = (req.Items ?? new List<VerifyOrderItem>()).Where(i => !string.IsNullOrWhiteSpace(i.OrderTestId)).GroupBy(i => i.OrderTestId).ToDictionary(g => g.Key, g => g.Last());
        var plan = new List<(LabOrderTest Test, string? Comment)>();
        var missing = new List<(LabOrderTest Test, string Reason)>();
        var kinds = new Dictionary<string, string>();
        foreach (var t in tests.Where(t => t.Result != null && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview)).OrderBy(t => t.DisplayOrder))
        {
            var c = await ClassifyAsync(t);
            if (req.CleanOnly && !c.IsClean) continue;
            items.TryGetValue(t.Id, out var item);
            var comment = string.IsNullOrWhiteSpace(item?.Comment) ? req.Comment : item!.Comment;
            kinds[t.Id] = c.Kind;
            if (c.Kind == VerifyGroupKinds.Clean) plan.Add((t, comment));
            else if (item?.Reviewed != true) missing.Add((t, c.Summary));
            else if (c.IsCritical && lab.CriticalRequireDoctorComment && string.IsNullOrWhiteSpace(comment)) missing.Add((t, "Критичне значення: потрібен коментар лікаря"));
            else plan.Add((t, comment));
        }
        if (missing.Count > 0)
            throw new LisException(409, ApiText.Errors.ConflictTitle,
                $"Перегляньте показники перед верифікацією направлення: {string.Join("; ", missing.Select(m => $"{RegistrationJournalEngine.TestTitle(m.Test.TestName, m.Test.TestCode)} — {m.Reason}"))}",
                new Dictionary<string, string[]> { ["orderTestIds"] = missing.Select(m => m.Test.Id).ToArray() }) { Code = "REVIEW_REQUIRED" };

        var verified = new List<string>();
        var skipped = new List<object>();
        var mode = req.CleanOnly ? VerificationModes.OrderClean : VerificationModes.Order;
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        foreach (var (t, comment) in plan)
        {
            try
            {
                _pendingVerifyMode = mode;
                await VerifyAsync(t.Id, new VerifyRequest { Comment = comment });
                verified.Add(t.Id);
            }
            catch (LisException ex) { skipped.Add(new { id = t.Id, code = ex.Code ?? "REJECTED", testCode = t.TestCode, reason = ex.Message }); }
            finally { _pendingVerifyMode = null; }
        }
        _audit.Log("VERIFY_ORDER", "lab_order", orderId, null, new
        {
            mode, verified = verified.Count, skipped = skipped.Count,
            confirmed = plan.Where(p => kinds.GetValueOrDefault(p.Test.Id) == VerifyGroupKinds.Confirm).Select(p => p.Test.TestCode),
            single = plan.Where(p => kinds.GetValueOrDefault(p.Test.Id) == VerifyGroupKinds.Single).Select(p => p.Test.TestCode)
        });
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return new { verified = verified.Count, verifiedIds = verified, skipped };
    }
}

// Мапінг сутностей → DTO (з allowedActions за машиною станів та роллю)
using System.Globalization;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Api.Services;

public static class DtoMapper
{
    public static PatientDto ToDto(OrdPatient p, DateTime? at = null) => MedLinkPeople.ToDto(p, at);

    public static string AgeGender(OrdPatient? p, DateTime at) => p == null ? "" : AgeGender(p.Birthday, p.Gender, at);

    public static string AgeGender(DateTime? birthday, string? genderCode, DateTime at)
    {
        var g = genderCode switch { "M" => "Ч", "F" => "Ж", _ => "—" };
        if (!birthday.HasValue) return g;
        var days = AgeUnits.AgeDays(birthday.Value, at);
        string age = days < 60 ? $"{(int)days} дн." : days < 730 ? $"{(int)(days / 30.4375)} міс." : $"{AgeUnits.AgeYears(birthday.Value, at)} р.";
        return $"{age}, {g}";
    }

    public static string FormatValue(double? numeric, string? text, int decimals)
    {
        if (numeric.HasValue) return numeric.Value.ToString("F" + Math.Clamp(decimals, 0, 6), CultureInfo.InvariantCulture);
        return text ?? "";
    }

    public static ResultDto ToDto(LabTestResult r, int decimals = 2, string? verifiedByName = null) => new()
    {
        Id = r.Id, NumericValue = r.NumericValue, StringValue = r.StringValue, DisplayValue = FormatValue(r.NumericValue, r.StringValue, decimals),
        Unit = r.Unit, NormLow = r.NormLow, NormHigh = r.NormHigh, CritLow = r.CritLow, CritHigh = r.CritHigh, ReferenceDisplay = r.ReferenceDisplay,
        Flag = r.Flag, AppliedLayerId = r.AppliedLayerId, AppliedLayerName = r.AppliedLayerName, DeltaPercent = r.DeltaPercent, DeltaAlert = r.DeltaAlert,
        PreviousValue = r.PreviousValue, PreviousAt = r.PreviousAt, AnalyzerId = r.AnalyzerId, AnalyzerFlags = r.AnalyzerFlags, RawMessageId = r.RawMessageId,
        IsAutoVerified = r.IsAutoVerified, AutoVerifyBlockReason = r.AutoVerifyBlockReason, VerifiedById = r.VerifiedById, VerifiedByName = verifiedByName,
        VerifiedAt = r.VerifiedAt, VerificationComment = r.VerificationComment, OperatorComment = r.OperatorComment, ReportText = r.ReportText, EnteredById = r.EnteredById,
        EnteredAt = r.EnteredAt, Version = r.Version, IsCalculated = r.IsCalculated, CalcFormula = r.CalcFormula,
        DilutionFactor = r.DilutionFactor, RawValue = r.RawValue, OutOfLinearity = r.OutOfLinearity, ReagentLotNumber = r.ReagentLotNumber,
        IsCorrected = r.IsCorrected, InstrumentValue = r.InstrumentValue
    };

    public static bool CanReadResults(IRolePolicy policy) => policy.Can(nameof(ApplicationOperations.ResultsRead));

    /// <summary>Результат конфіденційного тесту для користувача без права (FR-GAP-004): статус і час є, значення, норма й прапорець — ні.</summary>
    public static ResultDto MaskedDto(LabTestResult r) => new()
    {
        Id = r.Id, DisplayValue = ConfidentialPolicy.Masked, Flag = "NONE", ReferenceDisplay = "", EnteredAt = r.EnteredAt, VerifiedAt = r.VerifiedAt,
        IsAutoVerified = r.IsAutoVerified, Version = r.Version
    };

    public static OrderTestDto ToDto(LabOrderTest t, IRolePolicy policy, LabOrder? order = null)
    {
        var canReadResults = CanReadResults(policy);
        var confidential = ConfidentialPolicy.IsConfidential(t, order);
        var masked = confidential && !ConfidentialPolicy.CanRead(policy);
        return new OrderTestDto
        {
            Id = t.Id, OrderId = t.OrderId, SampleId = t.SampleId, Barcode = t.Sample?.Barcode, ProfileId = t.ProfileId, ProfileCode = t.Profile?.Code,
            TestId = t.TestId, TestCode = t.TestCode, TestName = t.TestName, Unit = t.Test?.Unit, ResultType = t.Test?.ResultType ?? "NUMERIC",
            DropdownOptions = t.Test?.ResultType == "DROPDOWN" ? t.Test.DropdownOptions : null,
            Status = t.Status, AssignedAnalyzerId = t.AssignedAnalyzerId, AnalyzerName = t.AssignedAnalyzer?.Name ?? (canReadResults ? t.Result?.Analyzer?.Name : null),
            IsReflex = canReadResults && t.IsReflex, ReflexFromTestId = canReadResults ? t.ReflexFromTestId : null,
            ReflexNeedsConfirmation = canReadResults && t.ReflexNeedsConfirmation, RejectReason = canReadResults ? t.RejectReason : null,
            DisplayOrder = t.DisplayOrder, ReleasedAt = t.ReleasedAt, PlannedReadyAt = t.PlannedReadyAt, AnalysisStartedAt = t.AnalysisStartedAt, AnalysisStartSource = t.AnalysisStartSource, LabSectionId = t.Test?.LabSectionId, LabSectionName = t.Test?.LabSection?.Name,
            PerformerId = t.PerformerId, PerformerName = t.Performer?.Name, OrderItemId = t.OrderItemId, RoutingStatus = t.RoutingStatus, RoutedBy = t.RoutedBy,
            IsConfidential = confidential, ResultMasked = masked && t.Result != null && canReadResults,
            Result = t.Result == null || !canReadResults ? null : masked ? MaskedDto(t.Result) : ToDto(t.Result, t.Test?.DecimalPlaces ?? 2),
            AllowedActions = policy.AllowedActions(LisEntities.OrderTest, t.Status)
        };
    }

    public static SampleDto ToDto(LabOrderSample s, IEnumerable<LabOrderTest> tests, IRolePolicy policy) => new()
    {
        Id = s.Id, OrderId = s.OrderId, Barcode = s.Barcode, ExternalBarcode = s.ExternalBarcode, TubeTypeId = s.TubeTypeId, TubeTypeName = s.TubeType?.Name, TubeColor = s.TubeType?.ColorCode,
        BiomaterialTypeId = s.BiomaterialTypeId, BiomaterialName = s.BiomaterialType?.Name, GroupNumb = s.GroupNumb, Status = s.Status,
        ParentSampleId = s.ParentSampleId, DerivationType = s.DerivationType, DerivationIndex = s.DerivationIndex, ContainerType = s.ContainerType, LabSectionId = s.LabSectionId, CurrentStage = s.CurrentStage,
        CollectedAt = s.CollectedAt, CollectedById = s.CollectedById, ReceivedAt = s.ReceivedAt, ReceivedById = s.ReceivedById, VolumeMl = s.VolumeMl,
        IsHemolyzed = s.IsHemolyzed, IsLipemic = s.IsLipemic, IsIcteric = s.IsIcteric, IsClotted = s.IsClotted, IsInsufficientVolume = s.IsInsufficientVolume,
        IsColdChainViolated = s.IsColdChainViolated, ReceiptTemperatureC = s.ReceiptTemperatureC, ColdChainNote = s.ColdChainNote, SampleWarnings = SampleColdChain.Warnings(s),
        RejectReason = s.RejectReason, PatientIdMethod = s.PatientIdMethod, CollectionPointId = s.CollectionPointId, IsReserveBarcode = s.IsReserveBarcode, TestCodes = tests.Where(t => t.SampleId == s.Id).Select(t => t.TestCode).ToList(),
        OrderOfDrawIndex = s.TubeType?.OrderOfDrawIndex ?? 99,
        OrderNumber = s.Order?.OrderNumber, PatientName = s.Order == null ? null : ConfidentialPolicy.PatientName(s.Order, ConfidentialPolicy.CanRead(policy)), IsUrgentCito = s.Order?.IsUrgentCito ?? false,
        PlannedVolumeMl = tests.Where(t => t.SampleId == s.Id && t.Test?.RequiredVolumeMl > 0).Sum(t => t.Test!.RequiredVolumeMl) is double v && v > 0 ? Math.Round(v, 3) : null,
        CapacityMl = s.TubeType == null ? null : TubePlanService.CapacityOf(s.TubeType),
        PlanReasons = string.IsNullOrEmpty(s.PlanReasons) ? new() : s.PlanReasons.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
        AllowedActions = policy.AllowedActions(LisEntities.Sample, s.Status)
    };

    /// <summary>Псевдо-картка анонімного пацієнта: лише код (FR-GAP-004).</summary>
    public static PatientDto AnonymousPatient(LabOrder o) => new()
    {
        Id = "", LastName = ConfidentialPolicy.AnonymousCaption(o), FirstName = "", FullName = ConfidentialPolicy.AnonymousCaption(o), Gender = o.Patient?.Gender ?? "U"
    };

    public static OrderDto ToDto(LabOrder o, IRolePolicy policy) => ToDto(o, policy, ConfidentialPolicy.MasksPatient(o, ConfidentialPolicy.CanRead(policy)));

    private static OrderDto ToDto(LabOrder o, IRolePolicy policy, bool patientMasked) => new()
    {
        IsBackdated = o.IsBackdated, BackdatedReason = o.BackdatedReason,
        Id = o.Id, OrderNumber = o.OrderNumber, PatientId = o.PatientId, Patient = patientMasked ? AnonymousPatient(o) : o.Patient == null ? null : ToDto(o.Patient, o.OrderDatetime),
        IsAnonymous = o.IsAnonymous, AnonymousCode = o.AnonymousCode, HasConfidential = ConfidentialPolicy.HasConfidential(o), PatientMasked = patientMasked, AnonymousPinLocked = o.AnonymousPinLockedAt != null, AnonymousIssuedAt = o.AnonymousIssuedAt,
        DoctorId = o.DoctorId, DoctorName = o.Doctor?.Caption, DepartmentId = o.DepartmentId, DepartmentName = o.Department?.Name,
        OrderDatetime = o.OrderDatetime, Status = o.Status, IsUrgentCito = o.IsUrgentCito, EhealthReferralId = o.EhealthReferralId, ReferralType = o.ReferralType, PayerId = o.PayerId, PayerName = o.Payer?.Name, PayerKind = o.Payer?.Kind, InsurancePolicyNumber = o.InsurancePolicyNumber, PayerAmount = o.PayerAmount, PatientAmount = o.PatientAmount, PaidAmount = o.PaidAmount, DiscountAmount = o.DiscountAmount, LimitExcessAmount = o.LimitExcessAmount, ReferralTypeName = ReferralTypes.Label(o.ReferralType), ReferralNumber = o.Referral?.RefNumber ?? o.PaperReferral?.RefNumber ?? o.ReferrerNumber, ReferralStatus = o.Referral?.Status?.Caption, EhealthStatus = o.EhealthStatus, EhealthStatusLabel = EhealthSubmitStatuses.Label(o.EhealthStatus), ReferrerOrganizationName = o.ReferrerOrganizationName, ReferrerDoctorName = o.ReferrerDoctorName ?? (o.ReferralType == ReferralTypes.Internal ? o.Doctor?.Caption : null), ClinicalNotes = o.ClinicalNotes,
        IsPregnant = o.IsPregnant, PregnancyWeek = o.PregnancyWeek, MenstrualPhase = o.MenstrualPhase, Icd10Code = o.Icd10Code, TotalPrice = o.TotalPrice,
        CreatedById = o.CreatedById, CreatedOn = o.CreatedOn, CompletedAt = o.CompletedAt, ReleasedAt = o.ReleasedAt,
        CitoDueAt = CitoSla.DueAt(o), CitoOverdue = CitoSla.IsOverdue(o, DateTime.UtcNow), CitoBreachedAt = CitoSla.DueAt(o) == null ? null : o.SlaBreachedAt, VerifyToken = o.VerifyToken, CancelReason = o.CancelReason,
        ReferralContext = o.ReferralContext, ReferralSource = ReferralSources.Of(o), MisReferralId = o.MisReferralId, MisReferralNumber = o.MisReferralNumber,
        RequestingDepartmentName = o.RequestingDepartmentName, Ward = o.Ward, Room = o.Room, Bed = o.Bed, PlannedCollectionAt = o.PlannedCollectionAt,
        PackageCode = o.PackageCode, PackageName = o.PackageName, PackageChangedByDoctor = o.PackageChangedByDoctor, DistributionStatus = o.DistributionStatus,
        Items = o.Items.OrderBy(i => i.DisplayOrder).Select(i => new OrderItemDto
        {
            Id = i.Id, InterventionCode = i.InterventionCode, InterventionName = i.InterventionName, ProfileId = i.ProfileId, Status = i.Status, SelectionSource = i.SelectionSource,
            SelectionMode = i.SelectionMode, PackageItemNo = i.PackageItemNo, Selected = i.Indicators.Where(x => x.IsSelected).Select(x => x.TestCode).ToList(),
            NotOrdered = i.Indicators.Where(x => !x.IsSelected).Select(x => x.TestCode).ToList(), AutoAdded = i.Indicators.Where(x => x.IsAutoAdded).Select(x => x.TestCode).ToList()
        }).ToList(),
        Samples = o.Samples.OrderBy(s => s.GroupNumb).Select(s => ToDto(s, o.Tests, policy)).ToList(),
        Tests = o.Tests.OrderBy(t => t.DisplayOrder).ThenBy(t => t.CreatedOn).Select(t => ToDto(t, policy, o)).ToList(),
        AllowedActions = OrderAllowedActions(o, policy)
    };

    private static readonly string[] NoLateCollectStatuses = { OrderStatuses.Cancelled, OrderStatuses.Rejected, OrderStatuses.Released };

    /// <summary>
    /// Дії замовлення за статусом і правами + «Забір біоматеріалу», поки є незабрані (PENDING) пробірки: після прийому першої пробірки
    /// замовлення вже «Прийнято», а решту пробірок дозабирають з картки (статус замовлення не змінюється).
    /// </summary>
    public static List<AllowedActionDto> OrderAllowedActions(LabOrder o, IRolePolicy policy)
    {
        var list = policy.AllowedActions(LisEntities.Order, o.Status);
        if (list.Any(a => a.Action == OrderActions.Collect) || NoLateCollectStatuses.Contains(o.Status)) return list;
        if (!o.Samples.Any(s => s.Status == SampleStatuses.Pending)) return list;
        if (!policy.AllowedActions(LisEntities.Sample, SampleStatuses.Pending).Any(a => a.Action == SampleActions.Collect)) return list;
        var label = LisStateMachine.OrderRules.First(r => r.Action == OrderActions.Collect).Label;
        list.Add(new AllowedActionDto(OrderActions.Collect, label, null));
        return list;
    }

    /// <summary>ANALYZER — результат має первинне повідомлення приладу (прийнятий коннектором), MANUAL — введений вручну, CORRECTED — значення приладу виправлено працівником.</summary>
    public static string? ResultSourceOf(LabTestResult? r)
        => r == null ? null : r.IsCorrected ? "CORRECTED" : r.RawMessageId != null && r.AnalyzerId != null ? "ANALYZER" : "MANUAL";

    public static WorklistRowDto ToWorklistRow(LabOrderTest t, bool isLockedOut, IRolePolicy policy, string? journalNumber = null)
    {
        var decimals = t.Test?.DecimalPlaces ?? 2;
        // Конфіденційні тести (FR-GAP-004): без права значення, норма, прапорець і дельта не віддаються; ПІБ анонімного пацієнта — кодом
        var canConfidential = ConfidentialPolicy.CanRead(policy);
        var confidential = ConfidentialPolicy.IsConfidential(t);
        var masked = confidential && !canConfidential;
        var r = masked ? null : t.Result;
        var flagBadge = WorklistDisplay.Flag(r?.Flag ?? "NONE");
        var statusBadge = WorklistDisplay.Status(t.Status);
        var tat = t.Profile?.TurnaroundHours ?? WorklistDisplay.DefaultTurnaroundHours;
        return new WorklistRowDto
        {
            FlagLabel = flagBadge.Label, FlagColor = flagBadge.Color, FlagIcon = flagBadge.Icon, FlagBlink = flagBadge.Blink,
            StatusLabel = statusBadge.Label, StatusColor = statusBadge.Color, StatusIcon = statusBadge.Icon,
            ReceivedAt = t.Sample?.ReceivedAt, TurnaroundHours = tat, IsOverdue = WorklistDisplay.IsOverdue(t.Sample?.ReceivedAt, tat, t.Status, DateTime.UtcNow),
            CitoDueAt = CitoSla.DueAt(t.Order), CitoOverdue = CitoSla.IsOverdue(t.Order, DateTime.UtcNow),
            SampleWarnings = SampleColdChain.Warnings(t.Sample), IsColdChainViolated = t.Sample?.IsColdChainViolated ?? false,
            OperatorComment = r?.OperatorComment, AnnulReason = t.Result?.AnnulReason,
            OrderTestId = t.Id, ResultId = t.Result?.Id, OrderId = t.OrderId, OrderNumber = t.Order?.OrderNumber ?? "", Barcode = t.Sample?.Barcode,
            PatientId = t.Order?.PatientId ?? "", PatientName = ConfidentialPolicy.PatientName(t.Order, canConfidential),
            PatientAgeGender = ConfidentialPolicy.MasksPatient(t.Order, canConfidential) ? "" : AgeGender(t.Order?.Patient, t.Order?.OrderDatetime ?? DateTime.UtcNow),
            TestCode = t.TestCode, TestName = t.TestName, IsConfidential = confidential, ValueMasked = masked && t.Result != null,
            Value = masked ? (t.Result == null ? null : ConfidentialPolicy.Masked) : r == null ? null : FormatValue(r.NumericValue, r.StringValue, decimals), NumericValue = r?.NumericValue, StringValue = r?.StringValue,
            MethodCode = r?.MethodCode ?? t.PlannedMethodCode ?? t.Test?.MethodCode, PlannedMethodCode = t.PlannedMethodCode, GroupCode = t.Test?.ParentTestCode,
            Unit = r?.Unit ?? t.Test?.Unit, NormLow = r?.NormLow, NormHigh = r?.NormHigh, ReferenceDisplay = r?.ReferenceDisplay, Flag = r?.Flag ?? "NONE",
            DeltaPercent = r?.DeltaPercent, DeltaAlert = r?.DeltaAlert ?? false, Status = t.Status, OrderStatus = t.Order?.Status ?? "",
            AnalyzerId = r?.AnalyzerId ?? t.AssignedAnalyzerId, AnalyzerName = r?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name,
            LabSectionId = t.Test?.LabSectionId, LabSectionName = t.Test?.LabSection?.Name, ProfileId = t.ProfileId, ProfileName = t.Profile?.Name, ReportText = r?.ReportText, JournalNumber = journalNumber, ReleasedAt = t.ReleasedAt,
            IsCito = t.Order?.IsUrgentCito ?? false, IsAutoVerified = t.Result?.IsAutoVerified ?? false, IsLockedOut = isLockedOut, IsReflex = t.IsReflex,
            AutoVerifyBlockReason = r?.AutoVerifyBlockReason, CalibrationWarning = r?.CalibrationWarning, EnteredAt = t.Result?.EnteredAt, VerifiedAt = t.Result?.VerifiedAt, AnalysisStartedAt = t.AnalysisStartedAt, AnalysisStartSource = t.AnalysisStartSource, OrderDatetime = t.Order?.OrderDatetime ?? DateTime.UtcNow,
            RoutingStatus = t.RoutingStatus, RoutedBy = t.RoutedBy, Source = t.Order == null ? null : ReferralSources.Of(t.Order), ResultSource = ResultSourceOf(r), InstrumentValue = r?.InstrumentValue, PrecheckStatus = r?.PrecheckStatus, VerificationMode = r?.VerificationMode, RequestingDepartment = t.Order?.RequestingDepartmentName,
            Bed = t.Order == null ? null : RoutingService.Bed(t.Order), PackageCode = t.Order?.PackageCode,
            IsCalculated = t.Test?.ResultType == "CALCULATED", Formula = t.Test?.ResultType == "CALCULATED" ? t.Test.Formula : null, RerunCount = t.RerunCount,
            DilutionFactor = r?.DilutionFactor, PlannedDilution = t.DilutionFactor, OutOfLinearity = r?.OutOfLinearity ?? false, ReagentLotNumber = r?.ReagentLotNumber,
            AllowedActions = policy.AllowedActions(LisEntities.OrderTest, t.Status)
        };
    }
}

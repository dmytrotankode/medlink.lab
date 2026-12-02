// Відображення доменної моделі ЛІС у ресурси FHIR R4: Patient, Practitioner, Organization, ServiceRequest, Specimen, Observation, DiagnosticReport,
// ObservationDefinition, ActivityDefinition. Видаються лише відкриті (released) результати; конфіденційні без дозволу передачі назовні — не видаються.
using MedLink.LIS.Api.Data.Entities;
using Hl7.Fhir.Model;
using F = Hl7.Fhir.Model;

namespace MedLink.LIS.Api.Services.Fhir;

public static class FhirMapper
{
    public static ResourceReference Ref(string type, string id, string? display = null) => new($"{type}/{id}") { Display = display };

    private static Meta Meta(DateTime? updated) => new() { LastUpdated = updated == null ? null : new DateTimeOffset(DateTime.SpecifyKind(updated.Value, DateTimeKind.Utc)), VersionId = "1" };
    private static string? Dt(DateTime? d) => d == null ? null : new DateTimeOffset(DateTime.SpecifyKind(d.Value, DateTimeKind.Utc)).ToString("yyyy-MM-ddTHH:mm:ssK");
    public static DateTimeOffset? Instant(DateTime? d) => d == null ? null : new DateTimeOffset(DateTime.SpecifyKind(d.Value, DateTimeKind.Utc));

    private static CodeableConcept LabCategory() =>
        new(FhirSystems.ObservationCategory, "laboratory", "Laboratory", "Лабораторне дослідження");

    // ------------------------------------------------------------------ Patient / Practitioner / Organization

    public static Patient Patient(OrdPatient p, IEnumerable<OrdPatientIdentifier> identifiers)
    {
        var r = new Patient { Id = p.Id, Meta = Meta(p.ModifiedOn ?? p.CreatedOn), Active = p.RecordState != RecordStates.Deleted };
        r.Identifier.Add(new Identifier(FhirSystems.PatientId, p.Id) { Use = Identifier.IdentifierUse.Usual });
        if (!string.IsNullOrWhiteSpace(p.Ipn)) r.Identifier.Add(new Identifier(FhirSystems.Rnokpp, p.Ipn) { Use = Identifier.IdentifierUse.Official });
        foreach (var i in identifiers.Where(i => i.System != FhirSystems.PatientId && !(FhirSystems.IsRnokpp(i.System) && i.Value == p.Ipn)))
            r.Identifier.Add(new Identifier(i.System, i.Value));
        var given = new[] { p.Name, p.MiddleName }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        r.Name.Add(new HumanName { Use = HumanName.NameUse.Official, Family = p.LastName, Given = given, Text = p.Caption });
        if (!string.IsNullOrWhiteSpace(p.LastNameLatin) || !string.IsNullOrWhiteSpace(p.FirstNameLatin))
            r.Name.Add(new HumanName { Use = HumanName.NameUse.Usual, Family = p.LastNameLatin, Given = string.IsNullOrWhiteSpace(p.FirstNameLatin) ? Array.Empty<string>() : new[] { p.FirstNameLatin! } });
        r.Gender = p.Sex switch { "male" => AdministrativeGender.Male, "female" => AdministrativeGender.Female, _ => AdministrativeGender.Unknown };
        if (p.Birthday != null) r.BirthDate = p.Birthday.Value.ToString("yyyy-MM-dd");
        if (!string.IsNullOrWhiteSpace(p.Phone)) r.Telecom.Add(new ContactPoint(ContactPoint.ContactPointSystem.Phone, ContactPoint.ContactPointUse.Mobile, p.Phone));
        if (!string.IsNullOrWhiteSpace(p.Email)) r.Telecom.Add(new ContactPoint(ContactPoint.ContactPointSystem.Email, null, p.Email));
        if (!string.IsNullOrWhiteSpace(p.Location)) r.Address.Add(new Address { Text = p.Location });
        return r;
    }

    public static Practitioner Practitioner(OrgEmployee e)
    {
        var r = new Practitioner { Id = e.Id, Meta = Meta(e.ModifiedOn ?? e.CreatedOn), Active = e.RecordState != RecordStates.Deleted };
        r.Identifier.Add(new Identifier(FhirSystems.Employee, e.Id));
        var p = e.Person;
        var given = new[] { p?.Name, p?.MiddleName }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        r.Name.Add(new HumanName { Use = HumanName.NameUse.Official, Family = p?.LastName, Given = given, Text = e.Caption ?? p?.Caption });
        if (!string.IsNullOrWhiteSpace(e.LabSettings?.PositionName)) r.Qualification.Add(new Practitioner.QualificationComponent { Code = new CodeableConcept { Text = e.LabSettings!.PositionName } });
        return r;
    }

    public static Organization Organization(TnTenant t, TnRequisites? req)
    {
        var r = new Organization { Id = t.Id, Meta = Meta(t.CreatedAt), Active = true, Name = string.IsNullOrWhiteSpace(req?.LegalName) ? t.Name : req!.LegalName };
        if (!string.IsNullOrWhiteSpace(req?.Edrpou)) r.Identifier.Add(new Identifier(FhirSystems.Edrpou, req!.Edrpou));
        r.Type.Add(new CodeableConcept("http://terminology.hl7.org/CodeSystem/organization-type", "prov", "Healthcare Provider", "Медична лабораторія"));
        if (!string.IsNullOrWhiteSpace(req?.Phone)) r.Telecom.Add(new ContactPoint(ContactPoint.ContactPointSystem.Phone, ContactPoint.ContactPointUse.Work, req!.Phone));
        if (!string.IsNullOrWhiteSpace(req?.Email)) r.Telecom.Add(new ContactPoint(ContactPoint.ContactPointSystem.Email, ContactPoint.ContactPointUse.Work, req!.Email));
        if (!string.IsNullOrWhiteSpace(req?.Address)) r.Address.Add(new Address { Text = req!.Address });
        return r;
    }

    // ------------------------------------------------------------------ ServiceRequest / Specimen

    public static string RequestStatus(LabFhirServiceRequest sr, LabOrder o, IEnumerable<LabOrderTest> tests)
    {
        if (sr.Status == FhirRequestStatuses.Revoked || o.Status is OrderStatuses.Cancelled or OrderStatuses.Rejected) return "revoked";
        var list = tests.ToList();
        if (list.Count > 0 && list.All(t => t.Status == OrderTestStatuses.Rejected || t.ReleasedAt != null)) return "completed";
        return "active";
    }

    public static ServiceRequest ServiceRequest(LabFhirServiceRequest sr, LabOrder o, IReadOnlyList<LabOrderTest> tests, Dictionary<string, (string System, string Code, string Name)> codes)
    {
        var r = new ServiceRequest
        {
            Id = sr.Id, Meta = Meta(sr.ModifiedOn ?? sr.CreatedOn), Intent = RequestIntent.Order,
            Status = RequestStatus(sr, o, tests) switch { "revoked" => F.RequestStatus.Revoked, "completed" => F.RequestStatus.Completed, _ => F.RequestStatus.Active },
            Priority = sr.Priority switch { "urgent" => RequestPriority.Urgent, "asap" => RequestPriority.Asap, "stat" => RequestPriority.Stat, _ => RequestPriority.Routine },
            Subject = Ref("Patient", o.PatientId), AuthoredOn = Dt(sr.CreatedOn)
        };
        r.Identifier.Add(new Identifier(string.IsNullOrEmpty(sr.IdentifierSystem) ? null : sr.IdentifierSystem, sr.IdentifierValue));
        r.Identifier.Add(new Identifier(FhirSystems.OrderNumber, o.OrderNumber) { Use = Identifier.IdentifierUse.Secondary });
        if (!string.IsNullOrWhiteSpace(sr.Requisition)) r.Requisition = new Identifier(null, sr.Requisition);
        r.Category.Add(new CodeableConcept("http://snomed.info/sct", "108252007", "Laboratory procedure", "Лабораторне дослідження"));
        var code = new CodeableConcept();
        foreach (var c in System.Text.Json.JsonSerializer.Deserialize<List<string>>(sr.Codes) ?? new())
            if (codes.TryGetValue(c, out var k)) { code.Coding.Add(new Coding(k.System, k.Code, k.Name)); code.Text ??= k.Name; }
        r.Code = code;
        foreach (var sid in tests.Where(t => t.SampleId != null).Select(t => t.SampleId!).Distinct()) r.Specimen.Add(Ref("Specimen", sid));
        if (o.IsUrgentCito && r.Priority == RequestPriority.Routine) r.Priority = RequestPriority.Urgent;
        return r;
    }

    public static Specimen Specimen(LabOrderSample s, LabOrder o, IEnumerable<string> requestIds)
    {
        var r = new Specimen
        {
            Id = s.Id, Meta = Meta(s.ModifiedOn ?? s.CreatedOn), Subject = Ref("Patient", o.PatientId),
            AccessionIdentifier = new Identifier(FhirSystems.Barcode, s.Barcode),
            Status = s.Status switch
            {
                SampleStatuses.Rejected => F.Specimen.SpecimenStatus.Unsatisfactory, SampleStatuses.Pending or SampleStatuses.Disposed => F.Specimen.SpecimenStatus.Unavailable,
                _ => F.Specimen.SpecimenStatus.Available
            },
            ReceivedTime = Dt(s.ReceivedAt)
        };
        r.Identifier.Add(new Identifier(FhirSystems.Barcode, s.Barcode));
        if (!string.IsNullOrWhiteSpace(s.ExternalBarcode)) r.Identifier.Add(new Identifier(null, s.ExternalBarcode) { Use = Identifier.IdentifierUse.Secondary });
        if (s.BiomaterialType != null) r.Type = new CodeableConcept(FhirSystems.Biomaterial, s.BiomaterialType.Code, s.BiomaterialType.Name, s.BiomaterialType.Name);
        if (s.CollectedAt != null) r.Collection = new F.Specimen.CollectionComponent { Collected = new FhirDateTime(Instant(s.CollectedAt)!.Value) };
        if (s.TubeType != null) r.Container.Add(new F.Specimen.ContainerComponent { Type = new CodeableConcept(FhirSystems.TubeType, s.TubeType.Code, s.TubeType.Name, s.TubeType.Name) });
        if (!string.IsNullOrWhiteSpace(s.RejectReason)) r.Note.Add(new Annotation { Text = s.RejectReason });
        foreach (var id in requestIds.Distinct()) r.Request.Add(Ref("ServiceRequest", id));
        return r;
    }

    // ------------------------------------------------------------------ Observation / DiagnosticReport

    /// <summary>Результат видається назовні: тест відкрито (released), є результат; конфіденційний — лише з дозволом передачі назовні.</summary>
    public static bool Visible(LabOrderTest t) =>
        t.ReleasedAt != null && t.Result != null && !(((t.Test?.IsConfidential ?? false) || (t.Profile?.IsConfidential ?? false)) && !(t.Test?.ConfidentialExternalAllowed ?? false));

    private static CodeableConcept? Interpretation(string flag) => flag switch
    {
        "LOW" => new CodeableConcept(FhirSystems.Interpretation, "L", "Low", "Нижче норми"),
        "HIGH" => new CodeableConcept(FhirSystems.Interpretation, "H", "High", "Вище норми"),
        "CRIT_LOW" => new CodeableConcept(FhirSystems.Interpretation, "LL", "Critical low", "Критично низьке"),
        "CRIT_HIGH" => new CodeableConcept(FhirSystems.Interpretation, "HH", "Critical high", "Критично високе"),
        "NORMAL" => new CodeableConcept(FhirSystems.Interpretation, "N", "Normal", "У межах норми"),
        "ABNORMAL" => new CodeableConcept(FhirSystems.Interpretation, "A", "Abnormal", "Відхилення"),
        _ => null
    };

    public static CodeableConcept TestCode(LabOrderTest t)
    {
        var c = new CodeableConcept { Text = t.TestName };
        c.Coding.Add(new Coding(FhirSystems.TestCode, t.TestCode, t.TestName));
        if (!string.IsNullOrWhiteSpace(t.Test?.LoincCode)) c.Coding.Add(new Coding(FhirSystems.Loinc, t.Test!.LoincCode, t.Test.NameEn));
        return c;
    }

    public static Observation Observation(LabOrderTest t, LabOrder o, string tenantId, string? requestId)
    {
        var res = t.Result!;
        var updated = new[] { res.ModifiedOn ?? res.CreatedOn, t.ReleasedAt ?? DateTime.MinValue }.Max();
        var r = new Observation
        {
            Id = t.Id, Meta = Meta(updated), Code = TestCode(t), Subject = Ref("Patient", o.PatientId),
            Status = res.AnnulledAt != null || t.Status == OrderTestStatuses.Rejected ? ObservationStatus.EnteredInError : res.Version > 1 ? ObservationStatus.Corrected : ObservationStatus.Final,
            Issued = Instant(t.ReleasedAt)
        };
        r.Identifier.Add(new Identifier(FhirSystems.LisBase + "/sid/result", res.Id));
        r.Category.Add(LabCategory());
        var effective = t.Sample?.CollectedAt ?? res.MeasuredAt ?? res.EnteredAt;
        r.Effective = new FhirDateTime(Instant(effective)!.Value);
        r.Performer.Add(Ref("Organization", tenantId));
        if (!string.IsNullOrWhiteSpace(res.VerifiedById)) r.Performer.Add(Ref("Practitioner", res.VerifiedById));
        if (r.Status != ObservationStatus.EnteredInError)
        {
            if (res.NumericValue != null) r.Value = FhirUcum.Quantity(res.NumericValue.Value, res.Unit);
            else if (!string.IsNullOrWhiteSpace(res.StringValue)) r.Value = new FhirString(res.StringValue);
            else if (!string.IsNullOrWhiteSpace(res.ReportText)) r.Value = new FhirString(res.ReportText);
            else r.DataAbsentReason = new CodeableConcept("http://terminology.hl7.org/CodeSystem/data-absent-reason", "not-performed", "Not Performed");
            var interp = Interpretation(res.Flag);
            if (interp != null) r.Interpretation.Add(interp);
            if (res.NormLow != null || res.NormHigh != null || !string.IsNullOrWhiteSpace(res.ReferenceDisplay))
            {
                var rr = new Observation.ReferenceRangeComponent { Text = string.IsNullOrWhiteSpace(res.ReferenceDisplay) ? null : res.ReferenceDisplay };
                if (res.NormLow != null) rr.Low = FhirUcum.Quantity(res.NormLow.Value, res.Unit);
                if (res.NormHigh != null) rr.High = FhirUcum.Quantity(res.NormHigh.Value, res.Unit);
                if (rr.Low != null || rr.High != null || rr.Text != null) r.ReferenceRange.Add(rr);
            }
        }
        else if (!string.IsNullOrWhiteSpace(res.AnnulReason)) r.Note.Add(new Annotation { Text = "Результат анульовано: " + res.AnnulReason });
        if (!string.IsNullOrWhiteSpace(res.VerificationComment)) r.Note.Add(new Annotation { Text = res.VerificationComment });
        if (!string.IsNullOrWhiteSpace(res.MethodCode)) r.Method = new CodeableConcept { Text = res.MethodCode };
        if (t.SampleId != null) r.Specimen = Ref("Specimen", t.SampleId);
        if (requestId != null) r.BasedOn.Add(Ref("ServiceRequest", requestId));
        return r;
    }

    /// <summary>Статус бланка: registered — нічого не видано; partial — видано частину; final — видано все (corrected — є виправлення); cancelled.</summary>
    public static F.DiagnosticReport.DiagnosticReportStatus ReportStatus(LabOrder o)
    {
        if (o.Status is OrderStatuses.Cancelled or OrderStatuses.Rejected && o.Tests.All(t => t.ReleasedAt == null)) return F.DiagnosticReport.DiagnosticReportStatus.Cancelled;
        var visible = o.Tests.Where(Visible).ToList();
        if (visible.Count == 0) return F.DiagnosticReport.DiagnosticReportStatus.Registered;
        var pending = o.Tests.Any(t => t.Status != OrderTestStatuses.Rejected && t.ReleasedAt == null);
        if (pending) return F.DiagnosticReport.DiagnosticReportStatus.Partial;
        return visible.Any(t => t.Result!.Version > 1) ? F.DiagnosticReport.DiagnosticReportStatus.Corrected : F.DiagnosticReport.DiagnosticReportStatus.Final;
    }

    public static string StatusCode(F.DiagnosticReport.DiagnosticReportStatus s) => s switch
    {
        F.DiagnosticReport.DiagnosticReportStatus.Partial => "partial", F.DiagnosticReport.DiagnosticReportStatus.Final => "final",
        F.DiagnosticReport.DiagnosticReportStatus.Corrected => "corrected", F.DiagnosticReport.DiagnosticReportStatus.Cancelled => "cancelled", _ => "registered"
    };

    public static DateTime ReportUpdated(LabOrder o) =>
        new[] { o.ModifiedOn ?? o.CreatedOn, o.ReleasedAt ?? DateTime.MinValue, o.Tests.Select(t => t.ReleasedAt ?? DateTime.MinValue).DefaultIfEmpty(DateTime.MinValue).Max() }.Max();

    public static DiagnosticReport DiagnosticReport(LabOrder o, string tenantId, IReadOnlyCollection<string> requestIds, Dictionary<string, string> requestByTest, string baseUrl)
    {
        var visible = o.Tests.Where(Visible).OrderBy(t => t.DisplayOrder).ToList();
        var r = new DiagnosticReport
        {
            Id = o.Id, Meta = Meta(ReportUpdated(o)), Status = ReportStatus(o), Subject = Ref("Patient", o.PatientId)
        };
        r.Identifier.Add(new Identifier(FhirSystems.OrderNumber, o.OrderNumber) { Use = Identifier.IdentifierUse.Usual });
        r.Category.Add(new CodeableConcept(FhirSystems.DiagnosticService, "LAB", "Laboratory", "Лабораторія"));
        var profiles = o.Tests.Where(t => t.Profile != null).Select(t => t.Profile!).DistinctBy(p => p.Id).ToList();
        r.Code = profiles.Count == 1 && o.Tests.All(t => t.ProfileId == profiles[0].Id)
            ? new CodeableConcept(FhirSystems.ProfileCode, profiles[0].Code, profiles[0].Name, profiles[0].Name)
            : new CodeableConcept(FhirSystems.Loinc, "11502-2", "Laboratory report", "Результати лабораторних досліджень");
        var collected = o.Samples.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt!.Value).DefaultIfEmpty().Min();
        if (collected != default) r.Effective = new FhirDateTime(Instant(collected)!.Value);
        var issued = visible.Select(t => t.ReleasedAt!.Value).DefaultIfEmpty().Max();
        if (issued != default) r.Issued = Instant(issued);
        r.Performer.Add(Ref("Organization", tenantId));
        foreach (var v in visible.Select(t => t.Result!.VerifiedById).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct()) r.ResultsInterpreter.Add(Ref("Practitioner", v!));
        foreach (var id in requestIds) r.BasedOn.Add(Ref("ServiceRequest", id));
        foreach (var sid in o.Tests.Where(t => t.SampleId != null).Select(t => t.SampleId!).Distinct()) r.Specimen.Add(Ref("Specimen", sid));
        foreach (var t in visible) r.Result.Add(Ref("Observation", t.Id, t.TestName));
        if (visible.Count > 0)
            r.PresentedForm.Add(new Attachment
            {
                ContentType = "application/pdf", Language = "uk", Url = $"{baseUrl}/Binary/{o.Id}", Title = $"Бланк результатів №{o.OrderNumber}",
                CreationElement = issued != default ? new FhirDateTime(Instant(issued)!.Value) : null
            });
        if (o.Status is OrderStatuses.Cancelled or OrderStatuses.Rejected && !string.IsNullOrWhiteSpace(o.CancelReason)) r.Conclusion = o.CancelReason;
        return r;
    }

    // ------------------------------------------------------------------ каталог

    public static ObservationDefinition ObservationDefinition(LabTestDefinition t)
    {
        var r = new ObservationDefinition { Id = t.Id, Meta = Meta(t.ModifiedOn ?? t.CreatedOn) };
        r.Identifier.Add(new Identifier(FhirSystems.TestCode, t.Code));
        r.Category.Add(LabCategory());
        var code = new CodeableConcept { Text = t.Name };
        code.Coding.Add(new Coding(FhirSystems.TestCode, t.Code, t.Name));
        if (!string.IsNullOrWhiteSpace(t.LoincCode)) code.Coding.Add(new Coding(FhirSystems.Loinc, t.LoincCode, t.NameEn));
        r.Code = code;
        r.PermittedDataType = new List<F.ObservationDefinition.ObservationDataType?>
        {
            t.ResultType is "NUMERIC" or "CALCULATED" ? F.ObservationDefinition.ObservationDataType.Quantity : F.ObservationDefinition.ObservationDataType.String
        };
        if (t.ResultType is "NUMERIC" or "CALCULATED")
        {
            var unit = new CodeableConcept { Text = string.IsNullOrWhiteSpace(t.Unit) ? null : t.Unit };
            var ucum = FhirUcum.Code(t.Unit);
            if (ucum != null) unit.Coding.Add(new Coding(FhirSystems.Ucum, ucum, t.Unit));
            r.QuantitativeDetails = new ObservationDefinition.QuantitativeDetailsComponent { Unit = unit, DecimalPrecision = t.DecimalPlaces };
        }
        if (!string.IsNullOrWhiteSpace(t.MethodCode)) r.Method = new CodeableConcept { Text = t.MethodCode };
        return r;
    }

    /// <summary>Замовна позиція каталогу: профіль (id «profile-…») або окремий показник (id «test-…»).</summary>
    public static ActivityDefinition ActivityDefinition(string id, string system, string code, string name, string? nameEn, decimal price, bool active, IEnumerable<string> testIds, DateTime? updated)
    {
        var r = new ActivityDefinition
        {
            Id = id, Meta = Meta(updated), Url = $"{FhirSystems.LisBase}/ActivityDefinition/{id}", Name = Safe(code), Title = name,
            Status = active ? PublicationStatus.Active : PublicationStatus.Retired, Kind = F.ActivityDefinition.RequestResourceType.ServiceRequest,
            Code = new CodeableConcept(system, code, name, name), Intent = RequestIntent.Order
        };
        r.Identifier.Add(new Identifier(system, code));
        if (!string.IsNullOrWhiteSpace(nameEn)) r.Description = nameEn;
        foreach (var t in testIds) r.ObservationResultRequirement.Add(Ref("ObservationDefinition", t));
        if (price > 0) r.Extension.Add(new Extension(FhirSystems.LisBase + "/StructureDefinition/price-uah", new Money { Value = price, Currency = Money.Currencies.UAH }));
        return r;
    }

    private static string Safe(string code)
    {
        var s = new string(code.Where(char.IsLetterOrDigit).ToArray());
        return s.Length == 0 || !char.IsUpper(s[0]) ? "Item" + s : s;
    }
}

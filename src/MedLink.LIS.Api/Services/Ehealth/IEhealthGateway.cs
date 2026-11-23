namespace MedLink.LIS.Api.Services.Ehealth;

public sealed record EhealthReferralLookup(string? Requisition = null, string? ServiceRequestId = null, string? PatientIpn = null, string Status = "active")
{
    public static bool IsValidIpn(string? s) => s is { Length: 10 } && s.All(char.IsAsciiDigit);
}

public sealed record EhealthLabReportSubmission(string PatientId, string ReportId, string SignedData, bool CheckExisting = false);

public enum EhealthSubmitOutcome
{
    Accepted,
    AlreadyRegistered
}

public sealed record EhealthSubmitResult(EhealthSubmitOutcome Outcome, string ReportId, EhealthJob? Job);

public enum EhealthSubmissionState { Registered, Pending, Failed, NotFound }

public sealed record EhealthSubmissionStatus(EhealthSubmissionState State, string ReportId, string? JobId, string? Error = null);

public sealed record EhealthGatewayInfo(string Provider, bool Ready, IReadOnlyList<string> Missing, bool Simulated);

public interface IEhealthGateway : IEhealthClient
{
    string ProviderName { get; }

    EhealthGatewayInfo Describe();

    Task<EhealthServiceRequest?> GetServiceRequestAsync(string serviceRequestId, CancellationToken ct = default);

    Task<List<EhealthServiceRequest>> SearchServiceRequestsByPatientAsync(string patientIpn, string status = "active", CancellationToken ct = default);

    async Task<List<EhealthServiceRequest>> FindServiceRequestsAsync(EhealthReferralLookup lookup, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(lookup.ServiceRequestId))
        {
            var one = await GetServiceRequestAsync(lookup.ServiceRequestId.Trim(), ct);
            return one == null ? new List<EhealthServiceRequest>() : new List<EhealthServiceRequest> { one };
        }
        if (!string.IsNullOrWhiteSpace(lookup.Requisition)) return await SearchServiceRequestsAsync(lookup.Requisition.Trim(), lookup.Status, ct);
        if (!string.IsNullOrWhiteSpace(lookup.PatientIpn))
        {
            var ipn = lookup.PatientIpn.Trim();
            if (!EhealthReferralLookup.IsValidIpn(ipn))
                throw new EhealthException(400, "ІПН (РНОКПП) пацієнта — 10 цифр", EhealthErrorKind.Validation, null, new[] { "$.tax_id: 10 цифр" });
            return await SearchServiceRequestsByPatientAsync(ipn, lookup.Status, ct);
        }
        throw new EhealthException(400, "Вкажіть номер направлення, його id або ІПН пацієнта", EhealthErrorKind.Validation);
    }

    Task<EhealthJob> CreateSpecimenAsync(string patientId, string signedData, CancellationToken ct = default);

    Task<EhealthJob> ProcessSpecimenAsync(string patientId, string specimenId, DateTime receivedTime, CancellationToken ct = default);

    Task<EhealthSpecimen?> GetSpecimenAsync(string patientId, string specimenId, CancellationToken ct = default);

    async Task<EhealthSubmitResult> SubmitSpecimenAsync(string patientId, string specimenId, string signedData, bool checkExisting = false, CancellationToken ct = default)
    {
        if (checkExisting && await GetSpecimenAsync(patientId, specimenId, ct) is { Status: not "entered_in_error" })
            return new EhealthSubmitResult(EhealthSubmitOutcome.AlreadyRegistered, specimenId, null);
        var job = await CreateSpecimenAsync(patientId, signedData, ct);
        return new EhealthSubmitResult(EhealthSubmitOutcome.Accepted, specimenId, job);
    }

    async Task<EhealthSubmitResult> SubmitLabReportAsync(EhealthLabReportSubmission submission, CancellationToken ct = default)
    {
        if (submission.CheckExisting && await GetDiagnosticReportAsync(submission.PatientId, submission.ReportId, ct) is { Status: "final" })
            return new EhealthSubmitResult(EhealthSubmitOutcome.AlreadyRegistered, submission.ReportId, null);
        var job = await SubmitDiagnosticReportPackageAsync(submission.PatientId, submission.SignedData, ct);
        return new EhealthSubmitResult(EhealthSubmitOutcome.Accepted, submission.ReportId, job);
    }

    async Task<EhealthSubmitResult> CancelLabReportAsync(string patientId, string reportId, string signedCancelPackage, CancellationToken ct = default)
    {
        if (await GetDiagnosticReportAsync(patientId, reportId, ct) is { Status: "entered_in_error" })
            return new EhealthSubmitResult(EhealthSubmitOutcome.AlreadyRegistered, reportId, null);
        var job = await CancelDiagnosticReportPackageAsync(patientId, signedCancelPackage, ct);
        return new EhealthSubmitResult(EhealthSubmitOutcome.Accepted, reportId, job);
    }

    async Task<EhealthSubmissionStatus> GetSubmissionStatusAsync(string patientId, string reportId, string? jobId = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(jobId))
        {
            var job = await GetJobAsync(jobId, ct);
            if (job.IsPending) return new EhealthSubmissionStatus(EhealthSubmissionState.Pending, reportId, jobId);
            if (job.IsFailed) return new EhealthSubmissionStatus(EhealthSubmissionState.Failed, reportId, jobId, job.Error);
        }
        var report = await GetDiagnosticReportAsync(patientId, reportId, ct);
        if (report == null) return new EhealthSubmissionStatus(string.IsNullOrWhiteSpace(jobId) ? EhealthSubmissionState.NotFound : EhealthSubmissionState.Pending, reportId, jobId);
        return new EhealthSubmissionStatus(report.Status == "final" ? EhealthSubmissionState.Registered : EhealthSubmissionState.Failed, reportId, jobId,
            report.Status == "final" ? null : "Звіт у ЄСОЗ має статус " + report.Status);
    }
}

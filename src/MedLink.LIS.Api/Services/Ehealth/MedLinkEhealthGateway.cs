using System.Text.Json.Nodes;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class MedLinkEhealthGateway : IEhealthGateway
{
    private readonly EhealthOptions _options;
    private readonly IEhealthTenantIdentity? _identity;
    private readonly Tenancy.ITenantContext? _tenant;
    public MedLinkEhealthGateway(EhealthOptions options, IEhealthTenantIdentity? identity = null, Tenancy.ITenantContext? tenant = null) { _options = options; _identity = identity; _tenant = tenant; }

    public string ProviderName => "MEDLINK";

    public EhealthGatewayInfo Describe()
    {
        var missing = new List<string> { "Бібліотеку eHealth MedLink не підключено до MedLinkEhealthGateway" };
        if (string.IsNullOrWhiteSpace(_options.MedLink.BaseUrl)) missing.Add("Ehealth:MedLink:BaseUrl");
        if (string.IsNullOrWhiteSpace(_identity?.ClientId(_tenant?.TenantId))) missing.Add(EhealthClient.ClientIdSettingHint);
        return new EhealthGatewayInfo(ProviderName, false, missing, false);
    }

    private EhealthException NotConnected(string operation, string sdkHint) =>
        new(501, $"Бібліотеку eHealth MedLink не підключено: операція «{operation}» (TODO(SDK): {sdkHint}). Налаштування Ehealth:Provider = MedLink без реалізації шлюзу.", EhealthErrorKind.Config);

    private void EnsureAllowed(EhealthOperation op)
    {
        if (!_options.IsAllowed(op)) throw new EhealthException(0, $"Операцію ЄСОЗ {op} вимкнено (Ehealth:MedLink:Operations:{op})", EhealthErrorKind.Disabled);
    }

    public Task<List<EhealthServiceRequest>> SearchServiceRequestsAsync(string requisition, string status = "active", CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.SearchRead); throw NotConnected("Пошук е-направлення за номером", "GET patients/service_requests?requisition=&status="); }

    public Task<EhealthServiceRequest?> GetServiceRequestAsync(string serviceRequestId, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.SearchRead); throw NotConnected("Деталі е-направлення", "GET patients/service_requests/{id}"); }

    public Task<List<EhealthServiceRequest>> SearchServiceRequestsByPatientAsync(string patientIpn, string status = "active", CancellationToken ct = default)
    {
        EnsureAllowed(EhealthOperation.SearchRead);
        throw NotConnected("Е-направлення пацієнта за ІПН", "метод бібліотеки пошуку е-направлень пацієнта за tax_id (у контракті проксі немає — потребує звірки); ІПН не передавати в адресі запиту, у журнал — маскувати");
    }

    public Task<EhealthJob> UseServiceRequestAsync(string serviceRequestId, string employeeEhealthId, string legalEntityEhealthId, string? programEhealthId = null, string? divisionEhealthId = null, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Use); throw NotConnected("Взяти е-направлення в роботу (use)", "PATCH patients/service_requests/{id}/actions/use {used_by_employee, used_by_legal_entity, program}"); }

    public Task<EhealthJob> ReleaseServiceRequestAsync(string serviceRequestId, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Use); throw NotConnected("Повернути е-направлення (release)", "PATCH patients/service_requests/{id}/actions/release"); }

    public Task<EhealthJob> CompleteServiceRequestAsync(string serviceRequestId, string completedWithType, string completedWithEhealthId, string? programServiceEhealthId = null, string? statusReason = "default", CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Complete); throw NotConnected("Погасити е-направлення (complete)", "PATCH patients/service_requests/{id}/actions/complete {completed_with}"); }

    public Task<EhealthJob> SubmitDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.SubmitDr); throw NotConnected("Відправити пакет діагностичного звіту", "POST patients/{patientId}/diagnostic_report_package {signed_data}; повернути EhealthJob (id job або синхронний результат)"); }

    public Task<EhealthJob> CancelDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.CancelDr); throw NotConnected("Скасувати пакет діагностичного звіту", "PATCH patients/{patientId}/diagnostic_report_package {signed_data}"); }

    public Task<EhealthDiagnosticReport?> GetDiagnosticReportAsync(string patientId, string reportId, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.SubmitDr); throw NotConnected("Прочитати діагностичний звіт", "GET patients/{patientId}/diagnostic_reports/{id}; 404 → null"); }

    public Task<EhealthJob> GetJobAsync(string jobId, CancellationToken ct = default)
        => throw NotConnected("Стан асинхронної операції (job)", "GET jobs/{id} → status pending|processed|failed; failed — результат job, а не виняток транспорту");

    public Task<EhealthJob> WaitForJobAsync(EhealthJob job, CancellationToken ct = default)
        => job.IsPending ? throw NotConnected("Очікування завершення job", "опитування GET jobs/{id} з витримками Ehealth:Http:SyncJobPollDelaysMs") : Task.FromResult(job);

    public Task<EhealthJob> CreateSpecimenAsync(string patientId, string signedData, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Specimen); throw NotConnected("Зареєструвати зразок біоматеріалу", "POST patients/{patientId}/specimens {signed_data} (OpenAPI ЄСОЗ; у контракті проксі немає); повернути EhealthJob"); }

    public Task<EhealthJob> ProcessSpecimenAsync(string patientId, string specimenId, DateTime receivedTime, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Specimen); throw NotConnected("Прийняти зразок у лабораторії (process)", "PATCH patients/{patientId}/specimens/{id}/actions/process {received_time}"); }

    public Task<EhealthSpecimen?> GetSpecimenAsync(string patientId, string specimenId, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Specimen); throw NotConnected("Прочитати зразок", "GET patients/{patientId}/specimens/{id}; 404 → null"); }

    public Task<EhealthJob> CreatePersonAsync(JsonNode person, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Person); throw NotConnected("Створити персону пацієнта", "POST persons {person} → job (у контракті проксі немає — вимога до команди проксі)"); }

    public Task<EhealthAuthLink> GetAuthLinkAsync(string? role = null, CancellationToken ct = default)
        => throw NotConnected("Посилання на вхід в ЄСОЗ", "GET auth/EhealthUILink/{role}?isReorganized=");

    public Task AuthByCodeAsync(string code, string? role = null, CancellationToken ct = default)
        => throw NotConnected("Обмін коду авторизації на токен", "POST auth {code, role_name}; токен зберігає сервіс MedLink, ЛІС його не бачить");

    public Task<bool> HasAccessTokenAsync(CancellationToken ct = default)
        => throw NotConnected("Перевірка наявності токена користувача", "GET auth/hasAccessToken");

    public Task RefreshAccessTokenAsync(CancellationToken ct = default)
        => throw NotConnected("Оновлення токена", "GET auth/update");

    public Task LogoutAsync(CancellationToken ct = default)
        => throw NotConnected("Вихід з ЄСОЗ", "GET auth/logout");

    public Task<JsonNode?> GetDictionaryAsync(string? name = null, CancellationToken ct = default)
        => throw NotConnected("Довідники ЄСОЗ", "GET dictionaries[/{name}]");

    public Task<JsonNode?> GetEquipmentsAsync(IReadOnlyDictionary<string, string>? query = null, CancellationToken ct = default)
    { EnsureAllowed(EhealthOperation.Equipment); throw NotConnected("Обладнання закладу", "GET equipments?…"); }
}

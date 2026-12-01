// Єдина точка запису «спільних» записів МІС: пацієнт ЛІС (ord_patient) і особа нового співробітника (cmn_person).
// Автономна ЛІС (міст вимкнено, Lab:MedLink:Enabled=false — за замовчуванням) створює їх у власній базі, як і раніше.
// Спільна база (Lab:MedLink:Enabled=true без окремого рядка підключення): ЛІС — модуль MedLink, записує в ті самі таблиці, як і автономна.
// У режимі моста до окремої бази МІС ЛІС НЕ створює й не змінює їх за власною ініціативою: нові пацієнти, редагування й видалення пацієнтів,
// створення співробітників відхиляються з 409 (код MIS_OWNED) — їх веде МІС. Дозволена лише проєкція картки пацієнта з МІС
// у таблиці ЛІС (MedLinkSyncService.ImportPatientAsync).
// Медичний висновок (DiagnosticReport) цей перелік не охоплює: у цій лінії його створює ЛІС і відправляє в ЄСОЗ власна вихідна черга.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;

namespace MedLink.LIS.Api.Services.MedLinkBridge;

public interface IMisRecords
{
    /// <summary>Міст з МІС увімкнено: пацієнти, особи й співробітники належать МІС.</summary>
    bool Bridged { get; }
    /// <summary>Новий пацієнт (автономний режим). У режимі моста — 409 (картки створює МІС).</summary>
    OrdPatient AddPatient(NewPatientRequest req);
    /// <summary>Зміна даних пацієнта. У режимі моста — 409.</summary>
    void UpdatePatient(OrdPatient patient, NewPatientRequest req);
    /// <summary>Видалення пацієнта. У режимі моста — 409.</summary>
    Task RemovePatientAsync(OrdPatient patient);
    /// <summary>Особа для нового співробітника (автономний режим). У режимі моста — 409: співробітників веде МІС.</summary>
    CmnPerson AddEmployeePerson();
    /// <summary>Проєкція картки пацієнта МІС у таблиці ЛІС. null — міст вимкнено або картки немає в МІС.</summary>
    Task<OrdPatient?> ImportPatientAsync(string cardId, CancellationToken ct = default);
}

public sealed class MisRecords : IMisRecords
{
    private readonly LisDbContext _db;
    private readonly IMedLinkDirectory _directory;
    private readonly IServiceProvider _services;

    public MisRecords(LisDbContext db, IMedLinkDirectory directory, IServiceProvider services)
    {
        _db = db; _directory = directory; _services = services;
    }

    /// <summary>Окрема база МІС. У спільній базі (ЛІС — модуль MedLink) картки пацієнтів і співробітників ведуться в тих самих таблицях, запис дозволено.</summary>
    public bool Bridged => _directory.Enabled && !_directory.Shared;

    private static ConflictException Blocked(string what) =>
        new($"{what} у лабораторії недоступне: пацієнти, особи та співробітники ведуться в МІС. Виконайте дію в МІС MedLink — зміни з'являться в лабораторії автоматично.") { Code = "MIS_OWNED" };

    public OrdPatient AddPatient(NewPatientRequest req)
    {
        if (Bridged) throw Blocked("Створення картки пацієнта");
        var patient = MedLinkPeople.NewPatient(req, _db.CurrentTenantId);
        _db.Patients.Add(patient);
        return patient;
    }

    public void UpdatePatient(OrdPatient patient, NewPatientRequest req)
    {
        if (Bridged) throw Blocked("Редагування картки пацієнта");
        MedLinkPeople.Apply(patient, req, isNew: false);
    }

    public Task RemovePatientAsync(OrdPatient patient)
    {
        if (Bridged) throw Blocked("Видалення картки пацієнта");
        _db.Patients.Remove(patient);
        return Task.CompletedTask;
    }

    public CmnPerson AddEmployeePerson()
    {
        if (Bridged) throw Blocked("Створення співробітника");
        return new CmnPerson();
    }

    public async Task<OrdPatient?> ImportPatientAsync(string cardId, CancellationToken ct = default)
    {
        if (!_directory.Enabled || !Guid.TryParse(cardId, out _)) return null;
        return await _services.GetRequiredService<MedLinkSyncService>().ImportPatientAsync(cardId, ct);
    }
}

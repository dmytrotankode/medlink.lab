using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthSignSessionRequest
{
    public List<string> OrderIds { get; set; } = new();
    public string? KeySource { get; set; }
}

public sealed class EhealthSpecimenSignedItem
{
    public string SampleId { get; set; } = "";
    public string? SignedData { get; set; }
    public SignerInfo? Signer { get; set; }
}

public sealed class EhealthSpecimenSubmitRequest
{
    public List<EhealthSpecimenSignedItem> Items { get; set; } = new();
}

public sealed partial class EhealthSignService
{
    private static readonly JsonSerializerOptions Js = new(JsonSerializerDefaults.Web);

    public object Signers()
    {
        var items = _signers.Available.Select(k =>
        {
            var s = _signers.Resolve(k);
            return new { keySource = k, label = EhealthKeySources.Label(k), signer = s.Name, interactive = s.IsInteractive, serverSide = s.SupportsServerSide, simulated = s.IsSimulated };
        }).ToList();
        return new { @default = _signers.DefaultKeySource, items, simulated = _options.Simulated };
    }

    public async Task<object> BeginSignSessionAsync(EhealthSignSessionRequest req)
    {
        IEhealthSigner signer;
        try { signer = _signers.Resolve(req.KeySource); }
        catch (EhealthException ex) { throw Problem(400, "sign-method-unavailable", "Спосіб підпису недоступний", ex.Message); }
        if (!signer.IsInteractive && !signer.SupportsServerSide)
            throw Problem(409, "browser-signing-required", "Підпис у браузері",
                "Ключ на робочому місці: підпишіть пачку у браузері віджетом КЕП (sign-queue/prepare → підпис → sign-queue/submit)");
        await RequireAuthAsync();
        var ids = CheckBatch(req.OrderIds);
        var cert = await TestCertificateAsync();
        var results = new List<SignSessionItemResult>();
        var items = new List<EhealthSignItem>();
        foreach (var id in ids)
        {
            try
            {
                await PrepareAsync(id);
                var sub = await LatestSubmitAsync(id) ?? throw new ConflictException("Пакет не підготовлено");
                items.Add(new EhealthSignItem(id, new UTF8Encoding(false).GetBytes(sub.PackageJson!)));
            }
            catch (LisException ex) { _db.ChangeTracker.Clear(); results.Add(new SignSessionItemResult(id, false, Reason(ex))); }
        }
        if (items.Count == 0) throw Problem(409, "nothing-to-sign", "Немає що підписувати", string.Join("; ", results.Select(r => $"{r.OrderId}: {r.Error}")));

        EhealthSignSession session;
        try { session = await signer.BeginAsync(items, new EhealthSignerContext(_current.EmployeeId, cert.Drfo, cert.Name)); }
        catch (EhealthException ex) { throw ProxyProblem(ex); }

        var row = new LabEhealthSignSession
        {
            KeySource = signer.KeySource, Signer = signer.Name, EmployeeId = _current.EmployeeId, CreatedBy = _current.EmployeeId,
            OrderIdsJson = JsonSerializer.Serialize(items.Select(i => i.Key).ToList()), ProviderSessionId = session.ProviderSessionId,
            State = EhealthSignSessionStates.AwaitingUser, ExpiresAt = session.ExpiresAt,
            UserActionJson = session.UserAction == null ? null : JsonSerializer.Serialize(session.UserAction, Js),
            ResultJson = JsonSerializer.Serialize(results, Js)
        };
        _db.EhealthSignSessions.Add(row);
        _audit.Log("EHEALTH_SIGN_SESSION_START", "lab_ehealth_sign_session", row.Id, null, new { row.KeySource, row.Signer, orders = items.Count, simulated = signer.IsSimulated });
        await _db.SaveChangesAsync();
        return await ApplySessionAsync(row.Id, session);
    }

    public async Task<object> GetSignSessionAsync(string id)
    {
        var row = await _db.EhealthSignSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Сесію підпису", id);
        if (row.EmployeeId != _current.EmployeeId) throw new ForbiddenException("Сесію підпису почав інший користувач: підпис КЕП особистий (FR-SGN-011)");
        if (row.State != EhealthSignSessionStates.AwaitingUser) return SessionDto(row);
        EhealthSignSession session;
        try { session = await _signers.Resolve(row.KeySource).GetSessionAsync(row.ProviderSessionId!); }
        catch (EhealthException ex) { throw ProxyProblem(ex); }
        return await ApplySessionAsync(row.Id, session);
    }

    private sealed record SignSessionItemResult(string OrderId, bool Ok, string? Error);

    private async Task<object> ApplySessionAsync(string id, EhealthSignSession s)
    {
        var expired = s.State == EhealthSignSessionState.AwaitingUser && s.ExpiresAt is { } exp && exp < DateTime.UtcNow;
        if (s.State == EhealthSignSessionState.AwaitingUser && !expired)
            return SessionDto(await _db.EhealthSignSessions.AsNoTracking().FirstAsync(x => x.Id == id));

        var final = s.State switch
        {
            EhealthSignSessionState.Completed => EhealthSignSessionStates.Completed,
            EhealthSignSessionState.Failed => EhealthSignSessionStates.Failed,
            _ => EhealthSignSessionStates.Expired
        };
        var now = DateTime.UtcNow;
        var claimed = await _db.EhealthSignSessions.Where(x => x.Id == id && x.State == EhealthSignSessionStates.AwaitingUser)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.State, final).SetProperty(x => x.CompletedAt, (DateTime?)now).SetProperty(x => x.ModifiedOn, (DateTime?)now));
        if (claimed == 0) return SessionDto(await _db.EhealthSignSessions.AsNoTracking().FirstAsync(x => x.Id == id));

        var row0 = await _db.EhealthSignSessions.AsNoTracking().FirstAsync(x => x.Id == id);
        var results = JsonSerializer.Deserialize<List<SignSessionItemResult>>(row0.ResultJson ?? "[]", Js) ?? new();
        string? error = s.Error;
        if (final == EhealthSignSessionStates.Completed)
        {
            SignerInfo? signer = null;
            try
            {
                signer = await CheckSignerAsync(new SignerInfo { Drfo = s.Certificate?.Drfo, Name = s.Certificate?.Name, CertSerial = s.Certificate?.CertSerial, ValidTo = s.Certificate?.ValidTo });
            }
            catch (LisException ex) { error = Reason(ex); }
            foreach (var item in s.Signed)
            {
                if (signer == null) { results.Add(new SignSessionItemResult(item.Key, false, error)); continue; }
                try
                {
                    await SubmitAsync(item.Key, new EhealthSubmitRequest { SignedData = item.SignedData, Signer = signer });
                    results.Add(new SignSessionItemResult(item.Key, true, null));
                }
                catch (LisException ex) { _db.ChangeTracker.Clear(); results.Add(new SignSessionItemResult(item.Key, false, Reason(ex))); }
            }
            if (signer == null) final = EhealthSignSessionStates.Failed;
        }
        else error ??= expired ? "Час на підтвердження підпису минув" : "Підпис не виконано";

        _db.ChangeTracker.Clear();
        var row = await _db.EhealthSignSessions.FirstAsync(x => x.Id == id);
        row.State = final; row.Error = error == null ? null : (error.Length > 1000 ? error[..1000] : error);
        row.ResultJson = JsonSerializer.Serialize(results, Js); row.UserActionJson = null;
        _audit.Log("EHEALTH_SIGN_SESSION_" + final, "lab_ehealth_sign_session", row.Id, null, new { row.KeySource, ok = results.Count(r => r.Ok), failed = results.Count(r => !r.Ok), error });
        await _db.SaveChangesAsync();
        return SessionDto(row);
    }

    private static object SessionDto(LabEhealthSignSession r)
    {
        var results = JsonSerializer.Deserialize<List<SignSessionItemResult>>(r.ResultJson ?? "[]", Js) ?? new();
        return new
        {
            r.Id, r.KeySource, keySourceLabel = EhealthKeySources.Label(r.KeySource), r.Signer, r.State, stateLabel = EhealthSignSessionStates.Label(r.State),
            userAction = r.UserActionJson == null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(r.UserActionJson),
            r.ExpiresAt, r.CreatedOn, r.CompletedAt, r.Error,
            orderIds = JsonSerializer.Deserialize<List<string>>(r.OrderIdsJson) ?? new(),
            results, ok = results.Count(x => x.Ok), failed = results.Count(x => !x.Ok)
        };
    }

    private async Task<LabOrder> LoadOrderWithSamplesAsync(string orderId) =>
        await _db.Orders.Include(o => o.Samples).ThenInclude(s => s.BiomaterialType).Include(o => o.Samples).ThenInclude(s => s.TubeType)
            .FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);

    private async Task<List<object>> SpecimensDtoAsync(string orderId) =>
        (await _db.EhealthSpecimens.AsNoTracking().Where(x => x.OrderId == orderId).OrderBy(x => x.CreatedOn).ToListAsync())
        .Select(x => (object)new { x.Id, x.SampleId, specimenId = x.EhealthId, x.Status, label = EhealthSpecimenStatuses.Label(x.Status), x.PackageHash, x.JobId, x.LastError, x.SignedOn, x.RegisteredAt }).ToList();

    public async Task<object> PrepareSpecimensAsync(string orderId)
    {
        var o = await LoadOrderWithSamplesAsync(orderId);
        await RequireAuthAsync();
        var (patientId, srId, _) = await _builder.RoutingAsync(o);
        var existing = await _db.EhealthSpecimens.Where(x => x.OrderId == o.Id).ToListAsync();
        var items = new List<object>();
        foreach (var sample in o.Samples.Where(s => s.Status != SampleStatuses.Rejected).OrderBy(s => s.DerivationIndex).ThenBy(s => s.Barcode))
        {
            var row = existing.Where(x => x.SampleId == sample.Id).OrderByDescending(x => x.CreatedOn).FirstOrDefault();
            if (row is { Status: EhealthSpecimenStatuses.Registered or EhealthSpecimenStatuses.Processing or EhealthSpecimenStatuses.Error })
            {
                items.Add(new { sampleId = sample.Id, sample.Barcode, specimenId = row.EhealthId, row.Status, label = EhealthSpecimenStatuses.Label(row.Status), problems = Array.Empty<string>(), package = (JsonElement?)null });
                continue;
            }
            var parent = sample.ParentSampleId == null ? null : existing.FirstOrDefault(x => x.SampleId == sample.ParentSampleId && x.Status == EhealthSpecimenStatuses.Registered)?.EhealthId;
            var collector = _identity.EmployeeId(sample.CollectedById ?? _current.EmployeeId);
            var specimenId = row is { Status: EhealthSpecimenStatuses.ReadyToSign } ? row.EhealthId : Uuid1.NewString();
            var (pkg, problems) = EhealthSpecimenBuilder.Build(sample, specimenId, collector, srId, parent, _options);
            if (pkg == null)
            {
                items.Add(new { sampleId = sample.Id, sample.Barcode, specimenId = (string?)null, Status = "NOT_READY", label = "Не готовий", problems = problems.ToArray(), package = (JsonElement?)null });
                continue;
            }
            if (row == null || row.EhealthId != specimenId)
            {
                row = new LabEhealthSpecimen { SampleId = sample.Id, OrderId = o.Id, EhealthId = specimenId, CreatedBy = _current.EmployeeId };
                _db.EhealthSpecimens.Add(row);
            }
            row.PatientId = patientId; row.PackageJson = pkg.Json; row.PackageHash = pkg.Hash; row.Status = EhealthSpecimenStatuses.ReadyToSign;
            row.SignedData = null; row.SignedBy = null; row.SignedOn = null; row.JobId = null; row.LastError = null;
            items.Add(new { sampleId = sample.Id, sample.Barcode, specimenId, row.Status, label = EhealthSpecimenStatuses.Label(row.Status), problems = Array.Empty<string>(),
                package = (JsonElement?)JsonSerializer.Deserialize<JsonElement>(pkg.Json) });
        }
        await _db.SaveChangesAsync();
        return new { orderId = o.Id, o.OrderNumber, patientId, items };
    }

    public async Task<object> SubmitSpecimensAsync(string orderId, EhealthSpecimenSubmitRequest req)
    {
        if (req.Items.Count == 0) throw ValidationException.Field("items", "Передайте підписані пакети зразків");
        var o = await _db.Orders.FirstOrDefaultAsync(x => x.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        await RequireAuthAsync();
        var results = new List<object>();
        foreach (var item in req.Items)
        {
            try
            {
                var row = await _db.EhealthSpecimens.Where(x => x.OrderId == o.Id && x.SampleId == item.SampleId).OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync()
                          ?? throw Problem(409, "specimen-not-ready", "Зразок не підготовлено", "Спершу підготуйте пакети зразків");
                if (row.Status is EhealthSpecimenStatuses.Registered or EhealthSpecimenStatuses.Processing)
                    throw new ConflictException($"Зразок уже відправлено: {EhealthSpecimenStatuses.Label(row.Status)}");
                if (row.Status != EhealthSpecimenStatuses.ReadyToSign || row.PackageJson == null)
                    throw Problem(409, "specimen-not-ready", "Зразок не підготовлено", "Підготуйте пакет зразка заново");
                if (string.IsNullOrWhiteSpace(item.SignedData)) throw ValidationException.Field("signedData", "Підпишіть пакет зразка КЕП");
                var signer = await CheckSignerAsync(item.Signer);
                var inspection = CadesInspector.Inspect(item.SignedData, new UTF8Encoding(false).GetBytes(row.PackageJson));
                if (!inspection.Valid) throw Problem(422, "signature-invalid", "Підпис не придатний до відправки", string.Join("; ", inspection.Errors));
                row.SignedData = item.SignedData.Trim(); row.SignedBy = _current.EmployeeId; row.SignedOn = DateTime.UtcNow; row.Status = EhealthSpecimenStatuses.Processing;
                await _outbox.EnqueueAsync(EhealthOutboxKinds.CreateSpecimen, row.Id, o.Id, $"CREATE_SPEC:{row.EhealthId}",
                    new { patientId = row.PatientId, specimenId = row.EhealthId, sampleId = row.SampleId, userId = _current.EmployeeId });
                _audit.Log("EHEALTH_SPECIMEN_QUEUED", "lab_ehealth_specimen", row.Id, null, new { row.PackageHash, signer.CertSerial });
                await _db.SaveChangesAsync();
                results.Add(new { sampleId = item.SampleId, ok = true, specimenId = row.EhealthId, error = (string?)null });
            }
            catch (LisException ex)
            {
                _db.ChangeTracker.Clear();
                results.Add(new { sampleId = item.SampleId, ok = false, specimenId = (string?)null, error = Reason(ex) });
            }
        }
        return new { orderId = o.Id, results, specimens = await SpecimensDtoAsync(o.Id) };
    }
}

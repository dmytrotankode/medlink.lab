using System.Text.Json.Nodes;
using Npgsql;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Шлюз MedLink→ЄСОЗ: читає чергу обміну ehe_outbox у базі ЛІС (контракт API_CONTRACT розд. 19), передає підписані пакети
/// в ЄСОЗ (емулятор /ehealth цього ж процесу), опитує job і пише результат у той самий рядок. Без Sandbox:Gateway:ConnectionString вимкнений.
/// </summary>
public sealed class EheOutboxGateway
{
    private readonly SandboxOptions _o;
    private readonly EhealthRegistry _ehealth;
    private readonly SandboxStore _store;
    private readonly SandboxJournal _journal;
    private readonly ILogger<EheOutboxGateway> _log;
    private readonly ScenarioEngine? _engine;

    public EheOutboxGateway(SandboxOptions o, EhealthRegistry ehealth, SandboxStore store, SandboxJournal journal, ILogger<EheOutboxGateway> log, ScenarioEngine? engine = null)
    { _o = o; _ehealth = ehealth; _store = store; _journal = journal; _log = log; _engine = engine; }

    public bool Enabled => !string.IsNullOrWhiteSpace(_o.Gateway.ConnectionString);

    private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

    private sealed record Row(string Id, string? TenantId, string Kind, string Payload, string? JobId, int Attempts, int PollAttempts);

    private sealed record Result(string Status, string? JobId = null, string? ErrorCode = null, string? Error = null, TimeSpan? Retry = null);

    /// <summary>Один прохід по черзі. Повертає кількість оброблених рядків.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        if (!Enabled) return 0;
        var done = 0;
        var tenants = _o.Gateway.TenantIds.Count > 0 ? _o.Gateway.TenantIds.Cast<string?>().ToList() : new List<string?> { null };
        foreach (var tenant in tenants)
        {
            await using var conn = new NpgsqlConnection(_o.Gateway.ConnectionString);
            await conn.OpenAsync(ct);
            if (tenant != null)
            {
                await using var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", conn);
                set.Parameters.AddWithValue("t", tenant);
                await set.ExecuteScalarAsync(ct);
            }
            await using (var release = new NpgsqlCommand(
                "UPDATE ehe_outbox SET status = CASE WHEN job_id IS NULL THEN 'NEW' ELSE 'WAITING_JOB' END, locked_by = NULL, locked_until = NULL, updated_at = @now " +
                "WHERE status = 'SENDING' AND locked_until < @now", conn))
            {
                release.Parameters.AddWithValue("now", Now);
                await release.ExecuteNonQueryAsync(ct);
            }
            var ids = new List<string>();
            await using (var q = new NpgsqlCommand("SELECT id FROM ehe_outbox WHERE status IN ('NEW','WAITING_JOB') AND (next_attempt_at IS NULL OR next_attempt_at <= @now) ORDER BY created_on LIMIT 50", conn))
            {
                q.Parameters.AddWithValue("now", Now);
                await using var rd = await q.ExecuteReaderAsync(ct);
                while (await rd.ReadAsync(ct)) ids.Add(rd.GetString(0));
            }
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();
                if (await ProcessAsync(conn, id, ct)) done++;
            }
        }
        return done;
    }

    private async Task<bool> ProcessAsync(NpgsqlConnection conn, string id, CancellationToken ct)
    {
        await using (var claim = new NpgsqlCommand(
            "UPDATE ehe_outbox SET status='SENDING', locked_by=@w, locked_until=@until, updated_at=@now " +
            "WHERE id=@id AND status IN ('NEW','WAITING_JOB') AND (next_attempt_at IS NULL OR next_attempt_at <= @now)", conn))
        {
            claim.Parameters.AddWithValue("w", _o.Gateway.WorkerId);
            claim.Parameters.AddWithValue("until", Now.AddSeconds(Math.Max(5, _o.Gateway.LockSeconds)));
            claim.Parameters.AddWithValue("now", Now);
            claim.Parameters.AddWithValue("id", id);
            if (await claim.ExecuteNonQueryAsync(ct) != 1) return false;
        }
        Row row;
        await using (var read = new NpgsqlCommand("SELECT id, tenant_id::text, kind, payload, job_id, attempts, poll_attempts FROM ehe_outbox WHERE id=@id", conn))
        {
            read.Parameters.AddWithValue("id", id);
            await using var rd = await read.ExecuteReaderAsync(ct);
            if (!await rd.ReadAsync(ct)) return false;
            row = new Row(rd.GetString(0), rd.IsDBNull(1) ? null : rd.GetString(1), rd.GetString(2), rd.IsDBNull(3) ? "{}" : rd.GetString(3), rd.IsDBNull(4) ? null : rd.GetString(4), rd.GetInt32(5), rd.GetInt32(6));
        }

        Result res;
        int attempts = row.Attempts, polls = row.PollAttempts;
        try
        {
            if (row.JobId == null) { attempts++; res = Send(row, attempts); }
            else { polls++; res = Poll(row); }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Шлюз ЄСОЗ: задача {Id} не оброблена", row.Id);
            res = attempts >= _o.Gateway.MaxAttempts ? new Result("DEAD", ErrorCode: "TRANSIENT", Error: "Спроби вичерпано: " + ex.Message) : new Result("NEW", ErrorCode: "TRANSIENT", Error: ex.Message, Retry: TimeSpan.FromSeconds(10));
        }

        await using (var upd = new NpgsqlCommand(
            "UPDATE ehe_outbox SET status=@s, job_id=COALESCE(@job, job_id), error_code=@code, last_error=@err, attempts=@a, poll_attempts=@p, " +
            "next_attempt_at=@next, locked_by=NULL, locked_until=NULL, done_at=CASE WHEN @s='DONE' THEN @now ELSE done_at END, updated_at=@now WHERE id=@id AND locked_by=@w", conn))
        {
            upd.Parameters.AddWithValue("s", res.Status);
            upd.Parameters.AddWithValue("job", (object?)res.JobId ?? DBNull.Value);
            upd.Parameters.AddWithValue("code", (object?)res.ErrorCode ?? DBNull.Value);
            upd.Parameters.AddWithValue("err", (object?)Trim(res.Error) ?? DBNull.Value);
            upd.Parameters.AddWithValue("a", attempts);
            upd.Parameters.AddWithValue("p", polls);
            upd.Parameters.AddWithValue("next", res.Retry is { } r ? Now.Add(r) : DBNull.Value);
            upd.Parameters.AddWithValue("now", Now);
            upd.Parameters.AddWithValue("id", row.Id);
            upd.Parameters.AddWithValue("w", _o.Gateway.WorkerId);
            await upd.ExecuteNonQueryAsync(ct);
        }
        _journal.Note("ehealth", $"Шлюз MedLink: {row.Kind} {row.Id[..Math.Min(8, row.Id.Length)]} → {res.Status}" + (res.Error != null ? $" ({res.Error})" : ""));
        lock (_store.Gate)
        {
            _store.State.Gateway.Add(new GatewayRec { OutboxId = row.Id, TenantId = row.TenantId, Kind = row.Kind, Status = res.Status, Message = res.Error, At = DateTime.UtcNow });
            if (_store.State.Gateway.Count > 500) _store.State.Gateway.RemoveRange(0, _store.State.Gateway.Count - 500);
        }
        _store.Touch();
        return true;
    }

    private static string? Trim(string? s) => s == null ? null : s.Length > 1000 ? s[..1000] : s;

    private Result Send(Row row, int attempts)
    {
        JsonNode? p;
        try { p = JsonNode.Parse(row.Payload); }
        catch (System.Text.Json.JsonException) { return new Result("FAILED", ErrorCode: "VALIDATION", Error: "Пакет задачі не є коректним JSON"); }
        string? S(string name) => p?[name]?.ToString();
        if (string.IsNullOrWhiteSpace(S("legalEntityId"))) return new Result("FAILED", ErrorCode: "CONFIG", Error: "Не вказано юрособу ЄСОЗ (legalEntityId)");
        if (string.IsNullOrWhiteSpace(S("userId"))) return new Result("FAILED", ErrorCode: "AUTH", Error: "Не вказано співробітника, що підписав пакет (userId)");
        // сценарій ЄСОЗ (недоступна, помилка, таймаут, відмова) діє і на шлях через шлюз, а не лише на прямі HTTP-запити
        var op = row.Kind switch { "COMPLETE_SR" => "service_requests.action", "CREATE_SPEC" => "specimens.create", _ => "dr_package" };
        var d = _engine?.Resolve("ehealth", op) ?? ScenarioDecision.Default;
        if (d.Label != "") _journal.Add(new JournalEntry { Direction = "NOTE", Module = "ehealth", Operation = op, Note = $"Шлюз MedLink: {row.Kind} {row.Id[..Math.Min(8, row.Id.Length)]}", Scenario = d.Label, CorrelationId = row.Id, Source = "gateway" });
        if (d.Outcome is ScenarioOutcomes.Down or ScenarioOutcomes.Error or ScenarioOutcomes.Timeout)
        {
            var why = d.Message ?? (d.Outcome == ScenarioOutcomes.Timeout ? "ЄСОЗ не відповіла вчасно" : d.Outcome == ScenarioOutcomes.Down ? "ЄСОЗ тимчасово недоступна (503)" : $"ЄСОЗ повернула помилку {d.Http ?? 500}");
            return attempts >= _o.Gateway.MaxAttempts ? new Result("DEAD", ErrorCode: "TRANSIENT", Error: "Спроби вичерпано: " + why) : new Result("NEW", ErrorCode: "TRANSIENT", Error: why, Retry: TimeSpan.FromSeconds(10 * attempts));
        }
        if (d.Outcome == ScenarioOutcomes.Reject)
            return new Result("FAILED", ErrorCode: "VALIDATION", Error: "ЄСОЗ відхилила запит: " + (d.Message ?? "Validation failed"));
        EhOutcome outcome = row.Kind switch
        {
            "SUBMIT_DR" => _ehealth.SubmitPackage(S("patientId") ?? "", S("signedData"), cancel: false),
            "CANCEL_DR" => _ehealth.SubmitPackage(S("patientId") ?? "", S("signedData"), cancel: true),
            "COMPLETE_SR" => string.IsNullOrWhiteSpace(S("serviceRequestId")) || string.IsNullOrWhiteSpace(S("reportId"))
                ? EhOutcome.Invalid422("$.serviceRequestId: serviceRequestId and reportId are required")
                : _ehealth.CompleteByGateway(S("serviceRequestId")!, S("reportId")!, S("legalEntityId")),
            "CREATE_SPEC" => _ehealth.CreateSpecimen(S("patientId") ?? "", S("signedData")),
            _ => EhOutcome.Fail(422, "validation_failed", $"Невідомий вид задачі {row.Kind}")
        };
        if (outcome.Ok) return new Result("WAITING_JOB", JobId: outcome.JobId, Retry: TimeSpan.FromSeconds(1));
        var text = "ЄСОЗ відхилила запит: " + (outcome.Invalid is { Count: > 0 } ? string.Join("; ", outcome.Invalid) : outcome.Message);
        return outcome.Http switch
        {
            422 or 400 or 404 => new Result("FAILED", ErrorCode: "VALIDATION", Error: text),
            409 => new Result("FAILED", ErrorCode: "CONFLICT", Error: text),
            401 or 403 => new Result("FAILED", ErrorCode: "AUTH", Error: text),
            _ => attempts >= _o.Gateway.MaxAttempts ? new Result("DEAD", ErrorCode: "TRANSIENT", Error: text) : new Result("NEW", ErrorCode: "TRANSIENT", Error: text, Retry: TimeSpan.FromSeconds(10 * attempts))
        };
    }

    private Result Poll(Row row)
    {
        var (status, job) = _ehealth.PollJob(row.JobId!);
        return status switch
        {
            "pending" => new Result("WAITING_JOB", Retry: TimeSpan.FromSeconds(2)),
            "processed" => new Result("DONE"),
            "failed" => new Result("FAILED", ErrorCode: "JOB_FAILED", Error: "ЄСОЗ не прийняла пакет: " + (job?.FailMessage ?? "помилка обробки")),
            _ => new Result("FAILED", ErrorCode: "JOB_FAILED", Error: "Job ЄСОЗ не знайдено")
        };
    }
}

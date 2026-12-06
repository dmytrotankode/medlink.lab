using System.Net;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// АТС (/pbx/api/v1): початок дзвінка з робочого місця (click-to-call) черговому лікарю. Дзвінок спершу «дзвонить»
/// (Sandbox:Pbx:RingSeconds), потім стан «answered»; номер без цифр відхиляється.
/// </summary>
public static class PbxModule
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/pbx/api/v1");

        g.MapPost("/calls", async (SandboxOptions o, SandboxStore store, ScenarioEngine engine, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            var body = await PayModule.ReadJsonAsync(r);
            var from = body?["from"]?.ToString()?.Trim();
            var to = body?["to"]?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(from)) return Error(HttpStatusCode.BadRequest, "invalid_from", "Не вказано внутрішній номер, з якого набирається дзвінок");
            if (string.IsNullOrWhiteSpace(to) || to.Count(char.IsDigit) < 3) return Error(HttpStatusCode.BadRequest, "invalid_to", "Не вказано номер абонента");
            var d = engine.Resolve("pbx", "call");
            var result = d.Outcome switch
            {
                ScenarioOutcomes.Reject => "busy", ScenarioOutcomes.Timeout => "no_answer", ScenarioOutcomes.Error or ScenarioOutcomes.Down => "failed", _ => "answered"
            };
            var call = new PbxCall
            {
                Id = Guid.NewGuid().ToString("N")[..12], From = from, To = to, Reference = body?["reference"]?.ToString(), StartedAt = DateTime.UtcNow.AddMilliseconds(d.DelayMs), Result = result,
                Hold = d.Manual, Scenario = d.Label
            };
            lock (store.Gate) store.State.PbxCalls[call.Id] = call;
            store.Touch();
            return Results.Json(Dto(o, call), statusCode: 201);
        });

        g.MapGet("/calls/{id}", (string id, SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            PbxCall? call;
            lock (store.Gate) store.State.PbxCalls.TryGetValue(id, out call);
            return call == null ? Error(HttpStatusCode.NotFound, "not_found", "Дзвінок не знайдено") : Results.Json(Dto(o, call));
        });
    }

    /// <summary>
    /// Стан дзвінка: спершу «ringing» (RingSeconds; «no_answer» — удесятеро довше), далі результат. Дзвінок, що чекає оператора (Hold),
    /// дзвонить до його рішення, але не довше за RingSeconds × 10 — потім «no_answer».
    /// </summary>
    public static string StatusOf(SandboxOptions o, PbxCall c)
    {
        if (c.DecidedAt != null) return c.Result;
        var ring = (DateTime.UtcNow - c.StartedAt).TotalSeconds;
        if (c.Hold) return ring < Math.Max(1, o.Pbx.RingSeconds) * 10 ? "ringing" : "no_answer";
        return ring < o.Pbx.RingSeconds * (c.Result == "no_answer" ? 10 : 1) ? "ringing" : string.IsNullOrEmpty(c.Result) ? "answered" : c.Result;
    }

    /// <summary>Рішення оператора пульту за абонента: answered | busy | no_answer | failed (лише поки дзвінок дзвонить).</summary>
    public static bool Decide(SandboxOptions o, PbxCall c, string result)
    {
        if (result is not ("answered" or "busy" or "no_answer" or "failed") || StatusOf(o, c) != "ringing") return false;
        c.Result = result; c.DecidedAt = DateTime.UtcNow; c.Hold = false;
        return true;
    }

    private static object Dto(SandboxOptions o, PbxCall c) => new
    {
        id = c.Id, from = c.From, to = c.To, reference = c.Reference, startedAt = c.StartedAt.ToString("o"), status = StatusOf(o, c)
    };

    private static IResult? Authorized(SandboxOptions o, HttpRequest r)
    {
        var key = r.Headers["X-Api-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key) || (!string.IsNullOrEmpty(o.Pbx.ApiKey) && !PayModule.FixedEquals(key, o.Pbx.ApiKey)))
            return Error(HttpStatusCode.Forbidden, "forbidden", "Невірний ключ АТС (X-Api-Key)");
        return null;
    }

    public static IResult Error(HttpStatusCode code, string errCode, string text) => Results.Json(new { errCode, errText = text }, statusCode: (int)code);
}

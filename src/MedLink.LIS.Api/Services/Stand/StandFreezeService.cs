// =============================================================================
// Заморозка стенду на час запису відео: поки діє, прокрутка вперед (нічна задача й кнопка пульта) нічого не змінює і відповідає 409 STAND_FROZEN.
// Стан глобальний (lab_stand_state, код stand.freeze) — для всіх організацій стенду. За замовчуванням 24 год, найдовше — FreezeMaxHours:
// забута заморозка не вимикає актуалізацію назавжди.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Stand;

public sealed class StandFreezeRequest
{
    /// <summary>До якого моменту (UTC); або hours — на скільки годин від зараз. Без обох — FreezeDefaultHours.</summary>
    public DateTime? Until { get; set; }
    public double? Hours { get; set; }
    public string? Reason { get; set; }
}

public sealed record StandFreezeDto(bool Active, DateTime? Until, string? Reason, string? SetBy);

public sealed class StandFreezeService
{
    public const string FrozenCode = "STAND_FROZEN";

    private readonly LisDbContext _db;
    private readonly TimeProvider _time;
    private readonly StandOptions _options;

    public StandFreezeService(LisDbContext db, TimeProvider time, IConfiguration cfg) { _db = db; _time = time; _options = StandOptions.From(cfg); }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<StandFreezeDto> GetAsync(CancellationToken ct = default)
    {
        var s = await _db.StandStates.AsNoTracking().FirstOrDefaultAsync(x => x.Code == LabStandState.FreezeCode, ct);
        var active = s?.FreezeUntil is { } until && until > Now;
        return new StandFreezeDto(active, active ? s!.FreezeUntil : null, active ? s!.Reason : null, active ? s!.SetBy : null);
    }

    public static LisException Frozen(StandFreezeDto f) =>
        new(409, "Стенд заморожено", $"Стенд заморожено до {f.Until:yyyy-MM-dd HH:mm} UTC" + (string.IsNullOrWhiteSpace(f.Reason) ? "" : $" ({f.Reason})") + " — актуалізація не виконується") { Code = FrozenCode };

    public async Task<StandFreezeDto> SetAsync(StandFreezeRequest req, string? setBy, CancellationToken ct = default)
    {
        var now = Now;
        var until = req.Until?.ToUniversalTime() ?? now.AddHours(req.Hours ?? _options.FreezeDefaultHours);
        if (until <= now) throw ValidationException.Field("until", "Час завершення заморозки має бути в майбутньому");
        if (until > now.AddHours(_options.FreezeMaxHours))
            throw ValidationException.Field("until", $"Заморозка — не довше {_options.FreezeMaxHours} год");
        var s = await _db.StandStates.FirstOrDefaultAsync(x => x.Code == LabStandState.FreezeCode, ct);
        if (s == null) _db.StandStates.Add(s = new LabStandState { Code = LabStandState.FreezeCode });
        s.FreezeUntil = until;
        s.Reason = string.IsNullOrWhiteSpace(req.Reason) ? "Запис відео" : req.Reason.Trim()[..Math.Min(req.Reason.Trim().Length, 500)];
        s.SetBy = setBy?[..Math.Min(setBy.Length, 250)];
        await _db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }

    public async Task<StandFreezeDto> ClearAsync(string? by, CancellationToken ct = default)
    {
        var s = await _db.StandStates.FirstOrDefaultAsync(x => x.Code == LabStandState.FreezeCode, ct);
        if (s != null)
        {
            s.FreezeUntil = null;
            s.SetBy = by?[..Math.Min(by.Length, 250)];
            await _db.SaveChangesAsync(ct);
        }
        return await GetAsync(ct);
    }
}

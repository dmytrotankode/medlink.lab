namespace MedLink.ExternalSandbox;

/// <summary>Операція модуля, на яку можна поставити сценарій. Async — асинхронне рішення «зовнішньої сторони» (job, рішення страхової, термінал).</summary>
public sealed record ScenarioOperation(string Code, string Title, bool Async = false, string? Hint = null);

/// <summary>
/// «Віртуальна зовнішня система» пісочниці: свій префікс API, облікові дані, стан, сценарії й сторінка пульту.
/// ЛІС звертається до модуля своїм справжнім клієнтом; перехід на реальну систему — лише адреса й ключ у конфігурації ЛІС.
/// </summary>
public interface ISandboxModule
{
    /// <summary>Код і перший сегмент шляху API (pay, prro, ehealth, mis, insurance, accounting, pbx).</summary>
    string Code { get; }
    string Title { get; }
    string Description { get; }
    IReadOnlyList<ScenarioOperation> Operations { get; }
    /// <summary>Магічні значення в даних, що дають певну відповідь (показуються оператору).</summary>
    IReadOnlyList<string> MagicValues { get; }
    /// <summary>Маршрути API модуля.</summary>
    void Map(WebApplication app);
    /// <summary>Дії оператора модуля (маршрути під /sandbox/{code}/…).</summary>
    void MapConsole(RouteGroupBuilder console);
    /// <summary>Фонова обробка (рішення, callback, черги).</summary>
    Task TickAsync(IServiceProvider sp, CancellationToken ct);
    /// <summary>Код операції запиту до API модуля; null — запит не журналюється і сценарії до нього не застосовуються (сторінки для людей).</summary>
    string? OperationOf(HttpRequest r);
    /// <summary>Чи обробляє модуль «Відмову» для цієї операції сам (бізнес-відмова у власному форматі); інакше — загальна 422.</summary>
    bool HandlesReject(string op);
    /// <summary>Тіло помилки у форматі протоколу системи.</summary>
    IResult Error(int status, string code, string message);
    /// <summary>Стан модуля на сторінці пульту (HTML).</summary>
    void RenderPanel(ConsolePage page);
    /// <summary>Короткий підсумок для огляду пульту.</summary>
    string Summary(SandboxState s);
    /// <summary>Шлях запиту для журналу (модуль може приховати секрет у шляху, напр. токен бота Telegram).</summary>
    string JournalPath(HttpRequest r);
}

public abstract class SandboxModule : ISandboxModule
{
    public abstract string Code { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }
    public abstract IReadOnlyList<ScenarioOperation> Operations { get; }
    public virtual IReadOnlyList<string> MagicValues => Array.Empty<string>();
    public abstract void Map(WebApplication app);
    public virtual void MapConsole(RouteGroupBuilder console) { }
    public virtual Task TickAsync(IServiceProvider sp, CancellationToken ct) => Task.CompletedTask;
    public abstract string? OperationOf(HttpRequest r);
    public virtual bool HandlesReject(string op) => false;
    public virtual IResult Error(int status, string code, string message) => Results.Json(new { code, message }, statusCode: status);
    public abstract void RenderPanel(ConsolePage page);
    public virtual string Summary(SandboxState s) => "";
    public virtual string JournalPath(HttpRequest r) => r.Path + r.QueryString;

    /// <summary>Шлях запиту без префікса модуля і версії API, напр. «payments/123/cancel».</summary>
    protected static string Rest(HttpRequest r, string prefix)
    {
        var p = r.Path.Value ?? "";
        return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? p[prefix.Length..].Trim('/') : p.Trim('/');
    }
}

/// <summary>Усі модулі пісочниці в порядку показу.</summary>
public sealed class ModuleRegistry
{
    public IReadOnlyList<ISandboxModule> All { get; }

    public ModuleRegistry(IEnumerable<ISandboxModule> modules) => All = modules.ToList();

    public ISandboxModule? Find(string? code) => All.FirstOrDefault(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Модуль за першим сегментом шляху.</summary>
    public ISandboxModule? ForPath(PathString path)
    {
        var p = (path.Value ?? "").TrimStart('/');
        var i = p.IndexOf('/');
        return Find(i < 0 ? p : p[..i]);
    }
}

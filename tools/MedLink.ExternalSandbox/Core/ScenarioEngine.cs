namespace MedLink.ExternalSandbox;

/// <summary>Результати сценарію, однакові для всіх модулів (див. API_CONTRACT розд. 20.5).</summary>
public static class ScenarioOutcomes
{
    public const string Ok = "ok", Reject = "reject", Partial = "partial", Error = "error", Timeout = "timeout", Down = "down", Slow = "slow";
    public static readonly string[] All = { Ok, Reject, Partial, Error, Timeout, Down, Slow };

    public static string Label(string o) => o switch
    {
        Ok => "Щасливий шлях", Reject => "Відмова", Partial => "Частково", Error => "Помилка сервісу", Timeout => "Без відповіді (таймаут)",
        Down => "Сервіс недоступний", Slow => "Повільна відповідь", _ => o
    };
}

/// <summary>Режими модуля: як «зовнішня система» відповідає, доки немає разових правил.</summary>
public static class ScenarioModes
{
    public const string Auto = "auto", Manual = "manual", Down = "down", Slow = "slow", Timeout = "timeout", Flaky = "flaky";
    public static readonly string[] All = { Auto, Manual, Down, Slow, Timeout, Flaky };

    public static string Label(string m) => m switch
    {
        Auto => "Автоматично", Manual => "Рішення оператора", Down => "Недоступна", Slow => "Повільно", Timeout => "Не відповідає", Flaky => "Нестабільно", _ => m
    };
}

public sealed class ModuleScenarioState
{
    public string Mode { get; set; } = ScenarioModes.Auto;
    /// <summary>Затримка відповіді в режимі «Повільно», мс.</summary>
    public int DelayMs { get; set; } = 5000;
    /// <summary>Частка відповідей 5xx у режимі «Нестабільно», %.</summary>
    public int FlakyPercent { get; set; } = 30;
}

/// <summary>Разове або постійне правило: «наступні N запитів операції X → результат Y».</summary>
public sealed class ScenarioRule
{
    public string Id { get; set; } = "";
    public string Module { get; set; } = "";
    /// <summary>Код операції модуля або «*» — будь-яка.</summary>
    public string Op { get; set; } = "*";
    public string Outcome { get; set; } = ScenarioOutcomes.Ok;
    /// <summary>Скільки разів ще спрацює; null — доки правило не видалять.</summary>
    public int? Remaining { get; set; }
    public int DelayMs { get; set; }
    public int? Http { get; set; }
    public string? Message { get; set; }
    public int Applied { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ScenarioState
{
    public Dictionary<string, ModuleScenarioState> Modules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ScenarioRule> Rules { get; set; } = new();
}

/// <summary>Рішення для конкретного запиту чи асинхронної операції.</summary>
public sealed record ScenarioDecision(string Outcome, int DelayMs = 0, int? Http = null, string? Message = null, string Source = "", string? RuleId = null)
{
    public static readonly ScenarioDecision Default = new(ScenarioOutcomes.Ok);

    /// <summary>Режим «Рішення оператора»: асинхронні операції чекають на дію в пульті.</summary>
    public bool Manual => Source == "mode:" + ScenarioModes.Manual;
    /// <summary>Нормальна обробка (щасливий шлях чи повільна відповідь).</summary>
    public bool Proceeds => Outcome is ScenarioOutcomes.Ok or ScenarioOutcomes.Slow or ScenarioOutcomes.Partial;
    /// <summary>Підпис для журналу: порожньо, якщо сценарій не втручався.</summary>
    public string Label => Source == "" ? "" : $"{Source}: {ScenarioOutcomes.Label(Outcome)}" + (DelayMs > 0 ? $", {DelayMs} мс" : "") + (Http is { } h ? $", HTTP {h}" : "");
}

/// <summary>
/// Рушій сценаріїв: режим модуля + разові правила «наступні N запитів» + заголовок X-Sandbox-Scenario у конкретному запиті.
/// Стан зберігається разом зі станом пісочниці (переживає перезапуск).
/// </summary>
public sealed class ScenarioEngine
{
    public const string HeaderName = "X-Sandbox-Scenario";
    public const string ItemKey = "sandbox.scenario";
    private readonly SandboxStore _store;
    private readonly object _rndGate = new();

    public ScenarioEngine(SandboxStore store) => _store = store;

    /// <summary>Джерело випадковості режиму «Нестабільно» (тести підставляють детерміноване).</summary>
    public Random Random { get; set; } = new();

    private ScenarioState S => _store.State.Scenario ??= new ScenarioState();

    public ModuleScenarioState ModeOf(string module)
    {
        lock (_store.Gate) return S.Modules.TryGetValue(module, out var m) ? m : new ModuleScenarioState();
    }

    public void SetMode(string module, string mode, int? delayMs = null, int? flakyPercent = null)
    {
        if (!ScenarioModes.All.Contains(mode)) throw new ArgumentException($"Невідомий режим «{mode}»");
        lock (_store.Gate)
        {
            if (!S.Modules.TryGetValue(module, out var m)) S.Modules[module] = m = new ModuleScenarioState();
            m.Mode = mode;
            if (delayMs is { } d) m.DelayMs = Math.Clamp(d, 0, 600_000);
            if (flakyPercent is { } f) m.FlakyPercent = Math.Clamp(f, 0, 100);
        }
        _store.Touch();
    }

    public ScenarioRule AddRule(string module, string? op, string outcome, int? count, int delayMs = 0, int? http = null, string? message = null)
    {
        if (!ScenarioOutcomes.All.Contains(outcome)) throw new ArgumentException($"Невідомий результат «{outcome}»");
        if (http is { } h && (h < 100 || h > 599)) throw new ArgumentException("Код HTTP має бути від 100 до 599");
        var rule = new ScenarioRule
        {
            Id = Guid.NewGuid().ToString("N")[..10], Module = module, Op = string.IsNullOrWhiteSpace(op) ? "*" : op.Trim(), Outcome = outcome,
            Remaining = count is > 0 ? count : null, DelayMs = Math.Clamp(delayMs, 0, 600_000), Http = http, Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        lock (_store.Gate) S.Rules.Add(rule);
        _store.Touch();
        return rule;
    }

    public bool RemoveRule(string id)
    {
        bool removed;
        lock (_store.Gate) removed = S.Rules.RemoveAll(r => r.Id == id) > 0;
        if (removed) _store.Touch();
        return removed;
    }

    public IReadOnlyList<ScenarioRule> Rules(string? module = null)
    {
        lock (_store.Gate) return S.Rules.Where(r => module == null || string.Equals(r.Module, module, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>Повертає модуль у режим «Автоматично» і прибирає його правила.</summary>
    public void Reset(string module)
    {
        lock (_store.Gate) { S.Modules.Remove(module); S.Rules.RemoveAll(r => string.Equals(r.Module, module, StringComparison.OrdinalIgnoreCase)); }
        _store.Touch();
    }

    /// <summary>Рішення для операції op модуля: спершу разові правила (за порядком створення), далі режим модуля.</summary>
    public ScenarioDecision Resolve(string module, string op, bool consume = true)
    {
        lock (_store.Gate)
        {
            var rule = S.Rules.FirstOrDefault(r => string.Equals(r.Module, module, StringComparison.OrdinalIgnoreCase) && (r.Op == "*" || string.Equals(r.Op, op, StringComparison.OrdinalIgnoreCase)));
            if (rule != null)
            {
                if (consume)
                {
                    rule.Applied++;
                    if (rule.Remaining is { } left) { rule.Remaining = left - 1; if (rule.Remaining <= 0) S.Rules.Remove(rule); }
                    _store.Touch();
                }
                var src = rule.Remaining == null ? "правило (постійне)" : "правило";
                return new ScenarioDecision(rule.Outcome, rule.DelayMs, rule.Http, rule.Message, src, rule.Id);
            }
            if (!S.Modules.TryGetValue(module, out var m)) return ScenarioDecision.Default;
            var mode = "mode:" + m.Mode;
            switch (m.Mode)
            {
                case ScenarioModes.Down: return new ScenarioDecision(ScenarioOutcomes.Down, Source: mode);
                case ScenarioModes.Timeout: return new ScenarioDecision(ScenarioOutcomes.Timeout, Source: mode);
                case ScenarioModes.Slow: return new ScenarioDecision(ScenarioOutcomes.Slow, m.DelayMs, Source: mode);
                case ScenarioModes.Flaky:
                    int roll;
                    lock (_rndGate) roll = Random.Next(100);
                    return roll < m.FlakyPercent ? new ScenarioDecision(ScenarioOutcomes.Error, 0, 503, "Тимчасовий збій сервісу", mode) : new ScenarioDecision(ScenarioOutcomes.Ok, Source: mode);
                case ScenarioModes.Manual: return new ScenarioDecision(ScenarioOutcomes.Ok, Source: mode);
                default: return ScenarioDecision.Default;
            }
        }
    }

    /// <summary>
    /// Сценарій одного запиту з заголовка X-Sandbox-Scenario: «reject», «error:503», «slow:2000», «timeout», «partial».
    /// Для ручної перевірки (curl) і тестів; клієнти ЛІС цей заголовок не надсилають.
    /// </summary>
    public static ScenarioDecision? FromHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        var parts = header.Trim().Split(':', 2);
        var outcome = parts[0].Trim().ToLowerInvariant();
        if (!ScenarioOutcomes.All.Contains(outcome)) return null;
        int.TryParse(parts.Length > 1 ? parts[1] : null, out var n);
        return outcome switch
        {
            ScenarioOutcomes.Slow => new ScenarioDecision(outcome, Math.Clamp(n, 0, 600_000), Source: "заголовок"),
            ScenarioOutcomes.Error or ScenarioOutcomes.Reject => new ScenarioDecision(outcome, 0, n is >= 100 and <= 599 ? n : null, Source: "заголовок"),
            _ => new ScenarioDecision(outcome, Source: "заголовок")
        };
    }
}

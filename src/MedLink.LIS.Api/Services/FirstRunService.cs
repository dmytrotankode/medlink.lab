// Майстер першого запуску (FR-ADM-007) і завантаження системного шаблону довідників у нову організацію (FR-TEN-004).
// Статус — три кроки: реквізити, довідники, перше замовлення. Завантаження шаблону виконує той самий сід організації, що й TenantSeeder
// при старті сервісу (ідемпотентно: кожна група довідників заповнюється лише якщо порожня, змін організації не перезаписує),
// тож нова організація, створена під час роботи сервісу, одразу отримує довідники, а не після перезапуску.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class FirstRunService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly IServiceProvider _services;
    private readonly IConfiguration _config;
    private readonly ILogger<FirstRunService> _logger;

    public FirstRunService(LisDbContext db, IRolePolicy policy, IAuditService audit, IServiceProvider services, IConfiguration config, ILogger<FirstRunService> logger)
    { _db = db; _policy = policy; _audit = audit; _services = services; _config = config; _logger = logger; }

    private async Task<Dictionary<string, int>> CountsAsync() => new()
    {
        ["biomaterials"] = await _db.BiomaterialTypes.CountAsync(t => t.RecordState != RecordStates.Deleted),
        ["sections"] = await _db.Sections.CountAsync(t => t.RecordState != RecordStates.Deleted),
        ["tests"] = await _db.Tests.CountAsync(t => t.RecordState != RecordStates.Deleted),
        ["profiles"] = await _db.Profiles.CountAsync(t => t.RecordState != RecordStates.Deleted),
        ["analyzerTypes"] = await _db.AnalyzerTypes.CountAsync(t => t.RecordState != RecordStates.Deleted),
        ["orders"] = await _db.Orders.CountAsync()
    };

    /// <summary>Три кроки майстра: реквізити, довідники, перше замовлення. isEmpty — жоден крок ще не виконано.</summary>
    public async Task<object> StatusAsync()
    {
        _policy.Require(nameof(ApplicationOperations.FirstRunSetup));
        return await BuildStatusAsync();
    }

    private async Task<object> BuildStatusAsync()
    {
        var req = await _db.Requisites.AsNoTracking().FirstOrDefaultAsync();
        var requisitesDone = req != null && !string.IsNullOrWhiteSpace(req.LegalName);
        var c = await CountsAsync();
        var dictionariesDone = c["tests"] > 0 && c["biomaterials"] > 0 && c["sections"] > 0;
        var steps = new[]
        {
            new FirstRunStep("requisites", "Реквізити лабораторії", "Назва, ЄДРПОУ, адреса, телефон, ліцензія — потрапляють на бланки результатів", requisitesDone, "/laboratory/admin/settings"),
            new FirstRunStep("dictionaries", "Довідники з системного шаблону", "Біоматеріали, тара, методики, підрозділи, показники, профілі та норми одним кліком; потім їх можна змінювати", dictionariesDone, "/laboratory/dictionaries"),
            new FirstRunStep("first-order", "Перше замовлення", "Зареєструйте пацієнта й створіть замовлення, щоб пройти весь шлях", c["orders"] > 0, "/laboratory/orders")
        };
        var doneCount = steps.Count(s => s.Done);
        return new
        {
            isFirstRun = doneCount < steps.Length && c["orders"] == 0,
            isEmpty = doneCount == 0,
            completed = doneCount,
            total = steps.Length,
            steps,
            counts = new { biomaterials = c["biomaterials"], sections = c["sections"], tests = c["tests"], profiles = c["profiles"], analyzerTypes = c["analyzerTypes"], orders = c["orders"] }
        };
    }

    /// <summary>Завантажити системний шаблон довідників у поточну організацію (лише в порожні групи; повторний виклик безпечний).</summary>
    public async Task<object> CopyTemplateAsync()
    {
        _policy.Require(nameof(ApplicationOperations.FirstRunSetup));
        var before = await CountsAsync();
        await TenantSeeder.SeedTenantAsync(_services, _db.CurrentTenantId, _config, _logger);
        _db.ChangeTracker.Clear();
        var after = await CountsAsync();
        var copied = after.Where(kv => kv.Key != "orders" && kv.Value > before[kv.Key]).ToDictionary(kv => kv.Key, kv => kv.Value - before[kv.Key]);
        var skipped = after.Where(kv => kv.Key != "orders" && kv.Value == before[kv.Key] && before[kv.Key] > 0).Select(kv => kv.Key).ToList();
        _audit.Log("COPY_TEMPLATE", "lab_test_definition", "first-run", null, new { copied, skipped }, "Завантаження системного шаблону довідників (майстер першого запуску)");
        await _db.SaveChangesAsync();
        return new { copied, skipped, status = await BuildStatusAsync() };
    }
}

public sealed record FirstRunStep(string Code, string Title, string Hint, bool Done, string Route);

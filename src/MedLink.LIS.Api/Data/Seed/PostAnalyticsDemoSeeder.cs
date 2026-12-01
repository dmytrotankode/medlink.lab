// Довідники постаналітики для демо-організації: критичні значення, шаблони етикеток, звіти конструктора, розклад розсилки звітів,
// автовідправка бланків; первинна архівна версія бланка для вже виданих замовлень; прибирання службових записів перевірок зі стенду.
// Кожен блок ідемпотентний: додається лише якщо в організації ще немає жодного запису цього виду.
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class PostAnalyticsDemoSeeder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly LisDbContext _db;
    private readonly ReportService _reports;
    private readonly ILogger<PostAnalyticsDemoSeeder> _log;

    public PostAnalyticsDemoSeeder(LisDbContext db, ReportService reports, ILogger<PostAnalyticsDemoSeeder> log) { _db = db; _reports = reports; _log = log; }

    public async Task SeedAsync()
    {
        _db.CurrentUserId = DemoDataSeeder.Admin;
        await CriticalValuesAsync();
        await LabelTemplatesAsync();
        var reportId = await DesignerReportsAsync();
        await SchedulesAsync(reportId);
        await DeliverySettingsAsync();
        await RemoveCheckRecordsAsync();
        await ArchiveReleasedAsync();
    }

    private async Task CriticalValuesAsync()
    {
        if (await _db.CriticalValues.AnyAsync()) return;
        var codes = CriticalValueService.Defaults.Select(d => d.Code).ToList();
        var known = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => t.Code).ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var d in CriticalValueService.Defaults.Where(d => known.Contains(d.Code)))
            _db.CriticalValues.Add(new LabCriticalValue
            {
                TestCode = d.Code, CritLow = d.Low, CritHigh = d.High, Unit = d.Unit, Source = "Типовий міжнародний перелік панічних значень",
                ApprovedById = DemoDataSeeder.Admin, ApprovedAt = now, ReviewDueAt = now.AddYears(1), IsActive = true
            });
        await _db.SaveChangesAsync();
    }

    private static string Fields(params LabelFieldDef[] fields) => JsonSerializer.Serialize(fields, Json);

    private async Task LabelTemplatesAsync()
    {
        if (await _db.LabelTemplates.AnyAsync()) return;
        _db.LabelTemplates.Add(new LabLabelTemplate
        {
            Name = "Пробірка 40×25 мм", WidthMm = 40, HeightMm = 25, Dpi = 203, PrinterLanguage = "ZPL", IsDefault = true,
            FieldsJson = Fields(
                new LabelFieldDef { Field = "patientName", X = 2, Y = 1.5, FontSize = 7, Bold = true, Width = 36 },
                new LabelFieldDef { Field = "birthDate", X = 2, Y = 5, FontSize = 6 },
                new LabelFieldDef { Field = "cito", X = 30, Y = 5, FontSize = 7, Bold = true },
                new LabelFieldDef { Field = "barcodeImage", X = 2, Y = 8.5, BarcodeType = "CODE128", BarcodeHeight = 9 },
                new LabelFieldDef { Field = "barcode", X = 2, Y = 18.5, FontSize = 6 },
                new LabelFieldDef { Field = "tube", X = 2, Y = 21.5, FontSize = 6, Width = 20 },
                new LabelFieldDef { Field = "testCodes", X = 22, Y = 21.5, FontSize = 6, Width = 16 })
        });
        _db.LabelTemplates.Add(new LabLabelTemplate
        {
            Name = "Пробірка 50×30 мм", WidthMm = 50, HeightMm = 30, Dpi = 203, PrinterLanguage = "EPL",
            FieldsJson = Fields(
                new LabelFieldDef { Field = "patientName", X = 2, Y = 1.5, FontSize = 8, Bold = true, Width = 46 },
                new LabelFieldDef { Field = "birthDate", X = 2, Y = 5.5, FontSize = 7 },
                new LabelFieldDef { Field = "orderNumber", X = 26, Y = 5.5, FontSize = 7 },
                new LabelFieldDef { Field = "barcodeImage", X = 2, Y = 9.5, BarcodeType = "CODE128", BarcodeHeight = 11 },
                new LabelFieldDef { Field = "barcode", X = 2, Y = 21.5, FontSize = 7 },
                new LabelFieldDef { Field = "collectedAt", X = 26, Y = 21.5, FontSize = 6 },
                new LabelFieldDef { Field = "testCodes", X = 2, Y = 25.5, FontSize = 6, Width = 46 })
        });
        await _db.SaveChangesAsync();
    }

    private async Task<string?> DesignerReportsAsync()
    {
        if (await _db.ReportDefinitions.AnyAsync(d => d.RecordState != RecordStates.Deleted))
            return await _db.ReportDefinitions.AsNoTracking().Where(d => d.RecordState != RecordStates.Deleted).OrderBy(d => d.CreatedOn).Select(d => d.Id).FirstOrDefaultAsync();
        var byDepartment = new LabReportDefinition
        {
            Name = "Направлення за відділеннями", Dataset = "orders", OwnerId = DemoDataSeeder.Admin, Roles = "LAB_ADMIN,LAB_HEAD,LAB_DOCTOR",
            Description = "Кількість направлень, сума і середній час до видачі за відділеннями",
            DefinitionJson = JsonSerializer.Serialize(new DesignerDefinition
            {
                GroupBy = { "department" },
                Aggregates = { new DesignerAggregate { Fn = "count", As = "Направлень" }, new DesignerAggregate { Field = "totalPrice", Fn = "sum", As = "Сума" }, new DesignerAggregate { Field = "tatHours", Fn = "avg", As = "Час до видачі, год" } },
                Sort = { new DesignerSort { Field = "department" } }
            }, Json)
        };
        var abnormal = new LabReportDefinition
        {
            Name = "Результати поза нормою за показниками", Dataset = "tests", OwnerId = DemoDataSeeder.Admin, Roles = "LAB_ADMIN,LAB_HEAD,LAB_DOCTOR",
            Description = "Скільки результатів поза референтним інтервалом за кожним показником",
            DefinitionJson = JsonSerializer.Serialize(new DesignerDefinition
            {
                Filters = { new DesignerFilter { Field = "isAbnormal", Op = "eq", Value = "true" } },
                GroupBy = { "testCode", "testName" },
                Aggregates = { new DesignerAggregate { Fn = "count", As = "Кількість" } },
                Sort = { new DesignerSort { Field = "testCode" } }
            }, Json)
        };
        _db.ReportDefinitions.AddRange(byDepartment, abnormal);
        await _db.SaveChangesAsync();
        return byDepartment.Id;
    }

    private async Task SchedulesAsync(string? customReportId)
    {
        if (await _db.ReportSchedules.AnyAsync(s => s.RecordState != RecordStates.Deleted)) return;
        var now = DateTime.UtcNow;
        _db.ReportSchedules.Add(new LabReportSchedule
        {
            Name = "Зведення для керівництва щопонеділка", ReportType = "management", ParamsJson = "{\"periodDays\":7}", Frequency = "WEEKLY", AtTime = "07:00", DayOfWeek = 1,
            Emails = "zav.kdl@medlink-lab.example", Format = "xlsx", OwnerId = DemoDataSeeder.Admin, NextRunAt = ReportScheduleService.NextRun("WEEKLY", "07:00", 1, null, now)
        });
        _db.ReportSchedules.Add(new LabReportSchedule
        {
            Name = "Критичні значення за минулий місяць", ReportType = "critical-notify", ParamsJson = "{\"previousMonth\":true}", Frequency = "MONTHLY", AtTime = "08:00", DayOfMonth = 1,
            Emails = "zav.kdl@medlink-lab.example", Format = "pdf", OwnerId = DemoDataSeeder.Admin, NextRunAt = ReportScheduleService.NextRun("MONTHLY", "08:00", null, 1, now)
        });
        if (customReportId != null)
            _db.ReportSchedules.Add(new LabReportSchedule { Name = "Направлення за відділеннями (збережені параметри)", ReportType = "custom:" + customReportId, ParamsJson = "{\"periodDays\":30}", Frequency = "NONE", Format = "xlsx", OwnerId = DemoDataSeeder.Admin });
        await _db.SaveChangesAsync();
    }

    private async Task DeliverySettingsAsync()
    {
        if (await _db.ReportDeliverySettings.AnyAsync()) return;
        var payer = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic).OrderBy(p => p.Name).FirstOrDefaultAsync()
                    ?? await _db.Payers.AsNoTracking().Where(p => p.Kind != PayerKinds.Patient).OrderBy(p => p.Name).FirstOrDefaultAsync();
        if (payer == null) return;
        _db.ReportDeliverySettings.Add(new LabReportDeliverySetting
        {
            TargetType = "CLIENT", TargetId = payer.Id, Channel = ReportDeliveryChannels.EmailLink, Mode = "EVERY_N_HOURS", EveryHours = 4, Format = "SEPARATE",
            Email = string.IsNullOrWhiteSpace(payer.Email) ? "results@clinic-partner.example" : payer.Email
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>Записи, створені автоматичними перевірками на стенді (умовний лікар і нульовий номер), прибираються з журналу дзвінків.</summary>
    private async Task RemoveCheckRecordsAsync()
    {
        var removed = await _db.PanicCalls.Where(c => c.Phone == "+380000000000" || c.DoctorNotifiedName == "Тест Лікар").ExecuteDeleteAsync();
        if (removed > 0) _log.LogInformation("Прибрано службових записів журналу дзвінків: {Count}", removed);
    }

    /// <summary>Видані замовлення без жодної архівної версії бланка отримують версію 1 (як при видачі).</summary>
    private async Task ArchiveReleasedAsync()
    {
        var archived = _db.ReportArchive.AsNoTracking().Select(a => a.OrderId);
        var ids = await _db.Orders.AsNoTracking().Where(o => o.Status == OrderStatuses.Released && !archived.Contains(o.Id)).OrderByDescending(o => o.ReleasedAt).Select(o => o.Id).Take(300).ToListAsync();
        foreach (var id in ids)
        {
            try { await _reports.ArchiveAsync(id, null); }
            catch (Exception ex) { _log.LogWarning(ex, "Архівна версія бланка {OrderId} не створена", id); }
        }
    }
}

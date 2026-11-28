// Ресурсна модель послуги (FR-RES-001…012) і технологічна карта — маршрут виконання (FR-ROU-001…020). ТЗ розд. 40.
// Матеріали й реагенти не дублюються: норми витрат — lab_cost_norm (FR-REA-005…008).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Види ресурсів послуги: персонал, обладнання, приміщення/умови (матеріали — lab_cost_norm).</summary>
public static class ResourceKinds
{
    public const string Personnel = "PERSONNEL", Equipment = "EQUIPMENT", Room = "ROOM";
    public static readonly string[] All = { Personnel, Equipment, Room };
    /// <summary>Вид ставки, що відповідає виду ресурсу.</summary>
    public static string RateKind(string kind) => kind switch { Personnel => RateKinds.Position, Equipment => RateKinds.Equipment, _ => RateKinds.Room };
}

public static class RateKinds
{
    public const string Position = "POSITION", Equipment = "EQUIPMENT", Room = "ROOM";
    public static readonly string[] All = { Position, Equipment, Room };
}

/// <summary>Етапи виконання послуги, до яких прив'язуються хвилини ресурсу.</summary>
public static class ResourceStages
{
    public const string Collection = "COLLECTION", Preparation = "PREPARATION", Analysis = "ANALYSIS", Verification = "VERIFICATION", Other = "OTHER";
    public static readonly string[] All = { Collection, Preparation, Analysis, Verification, Other };
}

/// <summary>[ЛІС] lab_resource_rate — ставка за годину: посади (POSITION), обладнання (EQUIPMENT: код приладу або типу), приміщення (ROOM).</summary>
[Table("lab_resource_rate")]
public class LabResourceRate : TenantEntity
{
    /// <summary>POSITION | EQUIPMENT | ROOM (RateKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = RateKinds.Position;
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Вартість години, грн.</summary>
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(512)] public string? Note { get; set; }
}

/// <summary>[ЛІС] lab_service_resource — ресурс на одне виконання дослідження (показника): персонал, обладнання або приміщення.</summary>
[Table("lab_service_resource")]
public class LabServiceResource : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    /// <summary>PERSONNEL | EQUIPMENT | ROOM (ResourceKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = ResourceKinds.Personnel;
    /// <summary>COLLECTION | PREPARATION | ANALYSIS | VERIFICATION | OTHER (ResourceStages).</summary>
    [MaxLength(16)] public string Stage { get; set; } = ResourceStages.Analysis;
    /// <summary>Код посади (PERSONNEL), типу приладу (EQUIPMENT) або типу приміщення (ROOM: BOX, LAMINAR…) — ключ ставки.</summary>
    [MaxLength(64)] public string ResourceCode { get; set; } = "";
    /// <summary>Конкретний прилад (EQUIPMENT), якщо задано.</summary>
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>Вимога допуску для персоналу: TEST | ANALYZER | SECTION | PROCEDURE і код (FR-GAP-040).</summary>
    [MaxLength(16)] public string? CompetencyKind { get; set; }
    [MaxLength(64)] public string? CompetencyCode { get; set; }
    /// <summary>Хвилини роботи/зайнятості на одне виконання (для обладнання — на серію).</summary>
    public decimal Minutes { get; set; }
    /// <summary>Позицій у серії (обладнання): вартість приладу ділиться на кількість позицій.</summary>
    public int PositionsPerSeries { get; set; } = 1;
    /// <summary>Умови (приміщення): «ламінарний бокс», «18–25 °C».</summary>
    [MaxLength(512)] public string? Conditions { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
}

public static class RouteDeviationKinds
{
    public const string Overdue = "OVERDUE", Skipped = "SKIPPED", Order = "ORDER", WrongAnalyzer = "WRONG_ANALYZER", NoCompetency = "NO_COMPETENCY", Reaction = "REACTION", Other = "OTHER";
    public static readonly string[] All = { Overdue, Skipped, Order, WrongAnalyzer, NoCompetency, Reaction, Other };
}

public static class RouteReactionTriggers
{
    public const string Hemolysis = "HEMOLYSIS", AnalyzerDown = "ANALYZER_DOWN", Cito = "CITO", Overdue = "OVERDUE";
    public static readonly string[] All = { Hemolysis, AnalyzerDown, Cito, Overdue };
}

public static class RouteReactionActions
{
    public const string Recollect = "RECOLLECT", AltAnalyzer = "ALT_ANALYZER", SendOut = "SEND_OUT", Priority = "PRIORITY", Escalate = "ESCALATE";
    public static readonly string[] All = { Recollect, AltAnalyzer, SendOut, Priority, Escalate };
}

/// <summary>Реакція етапу: при тригері — дія (гемоліз → повторний забір; прилад на ТО → інший прилад або send-out; CITO → пріоритет).</summary>
public sealed class RouteReaction
{
    public string Trigger { get; set; } = "";
    public string Action { get; set; } = "";
    public string? AltAnalyzerId { get; set; }
    public string? Note { get; set; }
}

/// <summary>Пункт чек-листа етапу.</summary>
public sealed class RouteChecklistItem
{
    public string Text { get; set; } = "";
    public bool Required { get; set; } = true;
}

/// <summary>[ЛІС] lab_route_map — технологічна карта (маршрут виконання): впорядкований перелік етапів для підрозділу/показника.</summary>
[Table("lab_route_map")]
public class LabRouteMap : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Підрозділ (lab_section.code), для якого діє маршрут; порожньо — для будь-якого.</summary>
    [MaxLength(64)] public string? SectionCode { get; set; }
    /// <summary>Показник (lab_test_definition.code), для якого діє маршрут; порожньо — для будь-якого показника підрозділу.</summary>
    [MaxLength(64)] public string? TestCode { get; set; }
    /// <summary>Маршрут за замовчуванням для підрозділу (або всієї лабораторії, якщо підрозділ не вказано).</summary>
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Через скільки хвилин після прострочення етапу ескалація переходить на рівень 2 (завідувач). Рівень 1 — одразу після прострочення.</summary>
    public int EscalationMinutes { get; set; } = 30;
    [MaxLength(1024)] public string? Note { get; set; }
}

/// <summary>[ЛІС] lab_route_step — етап технологічної карти.</summary>
[Table("lab_route_step")]
public class LabRouteStep : TenantEntity
{
    [MaxLength(64)] public string RouteId { get; set; } = "";
    public int Seq { get; set; }
    /// <summary>Код етапу — збігається з кодом стадії проби (lab_sample_stage_event.stage_code) або з вбудованими REGISTERED, COLLECTED, RECEIVED, VERIFIED, RELEASED.</summary>
    [MaxLength(32)] public string StageCode { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public bool IsRequired { get; set; } = true;
    /// <summary>Підрозділ-виконавець (tn_division) і/або підрозділ лабораторії.</summary>
    [MaxLength(64)] public string? DivisionId { get; set; }
    /// <summary>Роль/посада виконавця (код ставки POSITION) і вимога компетенції.</summary>
    [MaxLength(64)] public string? RoleCode { get; set; }
    [MaxLength(16)] public string? CompetencyKind { get; set; }
    [MaxLength(64)] public string? CompetencyCode { get; set; }
    /// <summary>Прилад етапу (lab_analyzer.id) і допустимі альтернативні прилади (id через кому).</summary>
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(512)] public string? AltAnalyzerIds { get; set; }
    /// <summary>Нормативний час виконання, хв.</summary>
    public int NormMinutes { get; set; }
    /// <summary>Нормативний час очікування перед наступним етапом (черга, транспортування), хв.</summary>
    public int NormWaitMinutes { get; set; }
    /// <summary>Допустиме відхилення, хв: прострочення починається після норма + очікування + допуск.</summary>
    public int ToleranceMinutes { get; set; }
    public string ChecklistJson { get; set; } = "[]";
    public string ReactionsJson { get; set; } = "[]";

    [NotMapped]
    public List<RouteChecklistItem> Checklist
    {
        get => JsonSerializer.Deserialize<List<RouteChecklistItem>>(ChecklistJson, JsonOpts) ?? new();
        set => ChecklistJson = JsonSerializer.Serialize(value, JsonOpts);
    }

    [NotMapped]
    public List<RouteReaction> Reactions
    {
        get => JsonSerializer.Deserialize<List<RouteReaction>>(ReactionsJson, JsonOpts) ?? new();
        set => ReactionsJson = JsonSerializer.Serialize(value, JsonOpts);
    }

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    /// <summary>Норма етапу з очікуванням і допуском — після неї етап вважається простроченим.</summary>
    [NotMapped] public int LimitMinutes => NormMinutes + NormWaitMinutes + ToleranceMinutes;
}

/// <summary>[ЛІС] lab_route_deviation — порушення маршруту: прострочений етап, пропуск, порушення порядку, не той прилад, відсутній допуск; ескалація.</summary>
[Table("lab_route_deviation")]
public class LabRouteDeviation : TenantEntity
{
    [MaxLength(64)] public string SampleId { get; set; } = "";
    [MaxLength(32)] public string? Barcode { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string RouteId { get; set; } = "";
    [MaxLength(32)] public string StageCode { get; set; } = "";
    /// <summary>OVERDUE | SKIPPED | ORDER | WRONG_ANALYZER | NO_COMPETENCY | REACTION | OTHER (RouteDeviationKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = RouteDeviationKinds.Overdue;
    public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Перевищення норми, хв (для OVERDUE).</summary>
    public int MinutesOver { get; set; }
    [MaxLength(512)] public string? Reason { get; set; }
    [MaxLength(64)] public string? ExecutorId { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>0 — без ескалації; 1 — старший зміни; 2 — завідувач підрозділу.</summary>
    public int EscalationLevel { get; set; }
    public DateTime? EscalatedAt { get; set; }
    [MaxLength(64)] public string? EscalatedToRole { get; set; }
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(64)] public string? ResolvedById { get; set; }
    [MaxLength(512)] public string? ResolutionNote { get; set; }
}

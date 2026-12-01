using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class SlideImageStatuses
{
    /// <summary>Піраміда тайлів будується.</summary>
    public const string Processing = "PROCESSING";
    public const string Ready = "READY";
    /// <summary>Файл не вдалося розібрати як зображення (DICOM, MRXS, пошкоджений файл тощо): зберігається лише оригінал.</summary>
    public const string Unsupported = "UNSUPPORTED";
    public const string Failed = "FAILED";
}

public static class SlideAnnotationKinds
{
    public const string Point = "POINT", Rect = "RECT", Polygon = "POLYGON", Ruler = "RULER", Text = "TEXT";
    public static readonly string[] All = { Point, Rect, Polygon, Ruler, Text };
}

/// <summary>Цифрове зображення скельця, з якого ЛІС будує піраміду тайлів для переглядача скелець.
/// Оригінал — lab_order_attachment (kind=WSI_IMAGE); великі файли зберігаються лише у файловому сховищі.</summary>
[Table("lab_path_slide_image")]
public class LabPathSlideImage : TenantEntity
{
    [MaxLength(64)] public string SlideId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string AttachmentId { get; set; } = "";
    [MaxLength(256)] public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    [MaxLength(64)] public string Sha256 { get; set; } = "";
    /// <summary>Оригінал лише у файловому сховищі (більший за ліміт зберігання в БД).</summary>
    public bool SourceOnDisk { get; set; }
    [MaxLength(16)] public string Status { get; set; } = SlideImageStatuses.Processing;
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int TileSize { get; set; } = 254;
    public int Overlap { get; set; } = 1;
    public int? Levels { get; set; }
    /// <summary>Мікрометрів на піксель по осях (з файлу сканера або введені вручну).</summary>
    public double? MppX { get; set; }
    public double? MppY { get; set; }
    /// <summary>Збільшення об'єктива сканера (з файлу).</summary>
    public int? ObjectivePower { get; set; }
    [MaxLength(512)] public string? ErrorText { get; set; }
    public DateTime? ReadyAt { get; set; }
}

/// <summary>Анотація лікаря на цифровому скельці: координати — у пікселях повного зображення.</summary>
[Table("lab_path_slide_annotation")]
public class LabPathSlideAnnotation : TenantEntity
{
    [MaxLength(64)] public string SlideId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? ImageId { get; set; }
    [MaxLength(16)] public string Kind { get; set; } = SlideAnnotationKinds.Point;
    /// <summary>JSON-масив точок [[x, y], …].</summary>
    [MaxLength(8000)] public string Points { get; set; } = "[]";
    [MaxLength(512)] public string? Label { get; set; }
    [MaxLength(16)] public string? Color { get; set; }
    /// <summary>Довжина (лінійка, периметр), мкм.</summary>
    public double? LengthUm { get; set; }
    /// <summary>Площа (прямокутник, полігон), мкм².</summary>
    public double? AreaUm2 { get; set; }
    [MaxLength(64)] public string? AuthorId { get; set; }
    [MaxLength(256)] public string? AuthorName { get; set; }
}

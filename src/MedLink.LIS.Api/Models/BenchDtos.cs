namespace MedLink.LIS.Api.Models;

/// <summary>Рядок лівої черги робочого столу / верифікації (рішення 4.8): одне направлення з лічильниками показників.</summary>
public sealed class BenchQueueRowDto
{
    public string OrderId { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    /// <summary>Номери в журналах підрозділів (№ журналу), без повторів.</summary>
    public List<string> RegNumbers { get; set; } = new();
    public string PatientName { get; set; } = "";
    public string PatientAgeGender { get; set; } = "";
    public string? Department { get; set; }
    public string? Bed { get; set; }
    /// <summary>Послуги (або підрозділи) стисло, через кому.</summary>
    public string ServicesShort { get; set; } = "";
    public DateTime? ReceivedAt { get; set; }
    public DateTime OrderDatetime { get; set; }
    public bool IsCito { get; set; }
    public DateTime? CitoDueAt { get; set; }
    public bool CitoOverdue { get; set; }
    public int Total { get; set; }
    public int WithResult { get; set; }
    /// <summary>Відхилення від норми (L/H/патологія), без критичних.</summary>
    public int Attention { get; set; }
    /// <summary>Критичні значення, ще не верифіковані.</summary>
    public int Critical { get; set; }
    public int Corrected { get; set; }
    public int Manual { get; set; }
    /// <summary>Показники з результатом, що чекають лікаря (RESULTED / NEEDS_REVIEW).</summary>
    public int AwaitingDoctor { get; set; }
    public int Verified { get; set; }
    /// <summary>TODO — є показники без результату; READY — усі з результатом, чекають лікаря; VERIFIED — усі закриті.</summary>
    public string ReviewState { get; set; } = "TODO";
}

public sealed class BenchQueueDto
{
    public List<BenchQueueRowDto> Items { get; set; } = new();
    public int Total { get; set; }
    /// <summary>Рядків робочого листа більше, ніж обробляє черга за раз (звузьте фільтр).</summary>
    public bool Truncated { get; set; }
}

public sealed class BenchTubeDto
{
    public string Barcode { get; set; } = "";
    public List<string> Warnings { get; set; } = new();
    public bool ColdChainViolated { get; set; }
}

public sealed class BenchOrderHeaderDto
{
    public string OrderId { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public List<string> RegNumbers { get; set; } = new();
    public string PatientId { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string PatientAgeGender { get; set; } = "";
    public string? Department { get; set; }
    public string? Bed { get; set; }
    public string? DoctorName { get; set; }
    public string? ClinicalNote { get; set; }
    public bool IsCito { get; set; }
    public DateTime? CitoDueAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public List<BenchTubeDto> Tubes { get; set; } = new();
    public int Total { get; set; }
    public int WithResult { get; set; }
}

/// <summary>Права панель: шапка направлення один раз + усі показники направлення (рядки робочого листа).</summary>
public sealed class BenchOrderDetailDto
{
    public BenchOrderHeaderDto Header { get; set; } = new();
    public List<WorklistRowDto> Tests { get; set; } = new();
}

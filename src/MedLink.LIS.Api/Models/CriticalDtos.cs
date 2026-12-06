namespace MedLink.LIS.Api.Models;

/// <summary>Налаштування критичних значень (GET / PUT /settings/critical).</summary>
public sealed class CriticalSettingsDto
{
    public string NotifyMode { get; set; } = "AFTER_WITHIN_N";
    /// <summary>Строк запису сповіщення, хв (critical_escalation_minutes).</summary>
    public int NotifyMinutes { get; set; } = 30;
    public List<string> Methods { get; set; } = new();
    public bool NotifyEnabled { get; set; }
    public bool ReadbackRequired { get; set; } = true;
    public bool PhoneRequired { get; set; }
    public bool RequireDoctorComment { get; set; } = true;
    public string? Reason { get; set; }
}

/// <summary>Запис сповіщення про критичне значення (POST /critical-notifications).</summary>
public sealed class CriticalNoticeRequest
{
    public List<string>? ResultIds { get; set; }
    public string? ResultId { get; set; }
    public string? Method { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientEmployeeId { get; set; }
    public string? RecipientRole { get; set; }
    /// <summary>Фактичний час сповіщення; не раніше виявлення і не пізніше теперішнього часу. Порожньо — зараз.</summary>
    public DateTime? NotifiedAt { get; set; }
    public bool Readback { get; set; }
    public string? Phone { get; set; }
    public string? Department { get; set; }
    public string? Comment { get; set; }
}

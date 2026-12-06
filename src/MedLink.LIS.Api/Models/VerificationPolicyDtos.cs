namespace MedLink.LIS.Api.Models;

/// <summary>Налаштування політики верифікації (GET / PUT /settings/verification).</summary>
public sealed class VerificationSettingsDto
{
    public string AutoverifyMode { get; set; } = "PRECHECK";
    public bool Suspended { get; set; }
    public string? SuspendReason { get; set; }
    public DateTime? SuspendedAt { get; set; }
    public string AbnormalInGroup { get; set; } = "CONFIRM";
    public string ManualInGroup { get; set; } = "CONFIRM";
    public bool CleanOrdersBulk { get; set; } = true;
    public string SelfPolicy { get; set; } = "ALLOW_MARKED";
    public string OwnCorrection { get; set; } = "ALLOW_MARKED";
    public bool RequireDoctorVerification { get; set; } = true;
    /// <summary>Причина зміни режиму (обов'язкова, якщо змінюється autoverifyMode або призупинення).</summary>
    public string? Reason { get; set; }
}

/// <summary>Верифікація направлення однією дією (POST /orders/{orderId}/verify).</summary>
public sealed class VerifyOrderRequest
{
    public List<VerifyOrderItem>? Items { get; set; }
    /// <summary>true — лише чисті показники направлення («Верифікувати чисті»); решта лишається.</summary>
    public bool CleanOnly { get; set; }
    public string? Comment { get; set; }
}

public sealed class VerifyOrderItem
{
    public string OrderTestId { get; set; } = "";
    /// <summary>Лікар переглянув показник (обов'язково для категорій CONFIRM і SINGLE).</summary>
    public bool Reviewed { get; set; }
    /// <summary>Коментар до показника (обов'язковий для критичного, якщо так налаштовано).</summary>
    public string? Comment { get; set; }
}

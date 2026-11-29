using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Services.Ehealth;

namespace MedLink.LIS.Api.Services.Mis;

internal static class MisJson
{
    public static List<JsonElement> AsArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array) return root.EnumerateArray().Select(e => e.Clone()).ToList();
        foreach (var name in new[] { "data", "value", "items", "results" })
        {
            if (Try(root, name, out var nested) && nested.ValueKind == JsonValueKind.Array)
                return nested.EnumerateArray().Select(e => e.Clone()).ToList();
        }
        return root.ValueKind == JsonValueKind.Object ? new List<JsonElement> { root.Clone() } : new List<JsonElement>();
    }

    /// <summary>
    /// Рядок активний. Поле recordState відсутнє — рядок активний, бо реальні списки МІС цього поля не повертають.
    /// Явне значення, відмінне від 2 (наприклад 4), виключає рядок.
    /// </summary>
    public static bool IsActive(JsonElement row)
    {
        if (!Try(row, "recordState", out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return true;
        return Int(row, "recordState") == 2;
    }

    public static bool HasIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !string.Equals(value.Trim(), "00000000-0000-0000-0000-000000000000", StringComparison.OrdinalIgnoreCase);

    public static int? EmployeeStatus(JsonElement row)
    {
        if (!Try(row, "status", out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        if (value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        if (string.Equals(text, nameof(EhealthEmployeeStatus.APPROVED), StringComparison.OrdinalIgnoreCase))
            return (int)EhealthEmployeeStatus.APPROVED;
        return Enum.TryParse<EhealthEmployeeStatus>(text, true, out var named) ? (int)named : null;
    }

    public static bool ApprovedEmployee(JsonElement row) =>
        IsActive(row) && EmployeeStatus(row) == (int)EhealthEmployeeStatus.APPROVED && !string.IsNullOrWhiteSpace(Str(row, "ehealthId"));

    public static string? Str(JsonElement row, string name)
    {
        if (!Try(row, name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind == JsonValueKind.Number) return value.GetRawText();
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean() ? "true" : "false";
        return null;
    }

    public static int IntRequired(JsonElement row, string name) => Int(row, name) ?? 0;

    public static int? Int(JsonElement row, string name)
    {
        if (!Try(row, name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }

    public static bool Bool(JsonElement row, string name)
    {
        if (!Try(row, name, out var value)) return false;
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        return value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed) && parsed;
    }

    public static decimal Dec(JsonElement row, string name)
    {
        if (!Try(row, name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)) return number;
        return value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
    }

    public static DateTime? Date(JsonElement row, string name)
    {
        if (!Try(row, name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            return parsed;
        return null;
    }

    public static JsonElement? Child(JsonElement row, string name) =>
        Try(row, name, out var value) && value.ValueKind == JsonValueKind.Object ? value.Clone() : null;

    public static List<JsonElement> Children(JsonElement row, string name)
    {
        if (!Try(row, name, out var value)) return new List<JsonElement>();
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(e => e.Clone()).ToList();
        return value.ValueKind == JsonValueKind.Object ? new List<JsonElement> { value.Clone() } : new List<JsonElement>();
    }

    public static string IdOf(JsonElement row) => Str(row, "id") ?? "";

    public static bool Same(string? left, string? right) =>
        !string.IsNullOrEmpty(left) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    public static bool UserIdEmpty(string? userId) => !HasIdentifier(userId);

    private static bool Try(JsonElement row, string name, out JsonElement value)
    {
        if (row.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in row.EnumerateObject())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }
}

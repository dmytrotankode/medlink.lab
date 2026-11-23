using System.Collections.Concurrent;

namespace MedLink.LIS.Api.Infrastructure;

public static class LabClock
{
    public const string DefaultTimeZone = "Europe/Kyiv";
    private static readonly ConcurrentDictionary<string, TimeZoneInfo> Zones = new();

    public static TimeZoneInfo Zone(string? timeZoneId) =>
        Zones.GetOrAdd(string.IsNullOrWhiteSpace(timeZoneId) ? DefaultTimeZone : timeZoneId.Trim(), Resolve);

    private static TimeZoneInfo Resolve(string timeZoneId)
    {
        var candidates = timeZoneId == DefaultTimeZone ? new[] { DefaultTimeZone, "Europe/Kiev", "FLE Standard Time" } : new[] { timeZoneId, DefaultTimeZone, "Europe/Kiev", "FLE Standard Time" };
        foreach (var id in candidates)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Local;
    }

    public static DateTime ToLab(this DateTime d, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), zone);

    public static DateTime ToLab(this DateTime d, string? timeZoneId) => d.ToLab(Zone(timeZoneId));
}

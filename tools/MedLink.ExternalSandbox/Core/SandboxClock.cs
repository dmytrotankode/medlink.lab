namespace MedLink.ExternalSandbox;

/// <summary>Київський час для пульту й розкладів МІС (сервер живе в UTC).</summary>
public static class SandboxClock
{
    public static readonly TimeZoneInfo Kyiv = Find();

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Europe/Kyiv", "Europe/Kiev", "FLE Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        return TimeZoneInfo.CreateCustomTimeZone("Kyiv+2", TimeSpan.FromHours(2), "Київ", "Київ");
    }

    public static DateTime ToKyiv(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Kyiv);

    /// <summary>UTC для дати й години за Києвом.</summary>
    public static DateTime KyivToUtc(DateTime kyivDate, int hour) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(kyivDate.Date.AddHours(hour), DateTimeKind.Unspecified), Kyiv);

    /// <summary>Чи входить зараз у вікно годин «07-19» за Києвом (порожньо — завжди).</summary>
    public static bool InHours(string? window, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(window)) return true;
        var p = window.Split('-', 2);
        if (p.Length != 2 || !int.TryParse(p[0], out var from) || !int.TryParse(p[1], out var to)) return true;
        var h = ToKyiv(utcNow).Hour;
        return from <= to ? h >= from && h < to : h >= from || h < to;
    }
}

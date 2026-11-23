namespace MedLink.LIS.Core.Barcodes;

public static class HocoBarcode
{
    public const string Prefix = "200";
    public const int Length = 12;
    public const long MaxId = 999_999_999;

    public static string Format(long id)
    {
        if (id < 0 || id > MaxId) throw new ArgumentOutOfRangeException(nameof(id), id, "Ідентифікатор послуги ХОЦО має бути від 0 до 999 999 999");
        return Prefix + id.ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool IsHoco(string? barcode)
    {
        var b = (barcode ?? "").Trim();
        return b.Length == Length && b.StartsWith(Prefix, StringComparison.Ordinal) && b.All(char.IsAsciiDigit);
    }

    public static bool TryParse(string? barcode, out long id)
    {
        id = 0;
        if (!IsHoco(barcode)) return false;
        return long.TryParse(barcode!.Trim()[Prefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id);
    }

    public static string Truncate(string barcode, int legacyLength, bool keepFull)
    {
        var b = barcode ?? "";
        if (b.Length <= legacyLength) return b;
        if (keepFull && IsLongNumeric(b)) return b;
        return b[..legacyLength];
    }

    public static bool IsLongNumeric(string? barcode)
    {
        var b = (barcode ?? "").Trim();
        return b.Length == Length && b.All(char.IsAsciiDigit);
    }
}

// =============================================================================
// MedLink LIS 4.0 — звірка парку приладів замовника з каталогом профілів коннектора (FR-TND-042).
// Вхід — CSV (UTF-8, роздільник «;» або «,» або табуляція) з переліком приладів; результат для кожного рядка:
//   PROFILE_FOUND  — є профіль у каталозі коннектора;
//   NO_PROFILE     — профілю немає (потрібна розробка/налаштування профілю);
//   NEEDS_USB_VCOM — профіль є, але прилад підключається по USB без підтвердженого віртуального COM-порту:
//                    потрібен USB-драйвер віртуального COM (або перехідник USB–RS-232), інакше коннектор прилад не побачить.
// Використовується і CLI «LabConnector fleet-check», і API/екраном ЛІС.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text;

namespace MedLink.LIS.Core.Protocols;

public sealed class FleetDevice
{
    public int Line { get; set; }
    public string Name { get; set; } = "";
    public string? Manufacturer { get; set; }
    /// <summary>Код профілю коннектора, якщо замовник уже знає його (необов'язково).</summary>
    public string? Code { get; set; }
    /// <summary>RS232 | USB | LAN | FILE | NONE (нормалізовано) або вихідний текст.</summary>
    public string? Interface { get; set; }
    /// <summary>Чи підтверджено, що USB-прилад з'являється в системі як віртуальний COM-порт: yes | no | unknown.</summary>
    public string VirtualCom { get; set; } = "unknown";
    public string? Serial { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Protocol { get; set; }
    public string? Notes { get; set; }
}

public sealed class FleetResult
{
    public int Line { get; set; }
    public string Name { get; set; } = "";
    public string? Manufacturer { get; set; }
    public string? Interface { get; set; }
    public string? Serial { get; set; }
    public int Quantity { get; set; } = 1;
    /// <summary>PROFILE_FOUND | NO_PROFILE | NEEDS_USB_VCOM</summary>
    public string Status { get; set; } = FleetCheck.NoProfile;
    public string? ProfileCode { get; set; }
    public string? ProfileName { get; set; }
    public string? ExchType { get; set; }
    public string? ParserKind { get; set; }
    public int MatchScore { get; set; }
    public bool NeedsUsbVcom { get; set; }
    public string Recommendation { get; set; } = "";
}

public static class FleetCheck
{
    public const string ProfileFound = "PROFILE_FOUND", NoProfile = "NO_PROFILE", NeedsUsbVcom = "NEEDS_USB_VCOM";

    // Тексти рекомендацій (українською, як зберігаються у звірці); англійські відповідники — в API (ApiMessagesData), за Accept-Language.
    public const string RecNoProfile = "Профілю в каталозі коннектора немає: потрібен зразок обміну (лог порту/файл) і протокол обміну від виробника для створення профілю.";
    public const string RecVcomSuffix = " Додатково: USB-підключення потребує віртуального COM-порту.";
    public const string RecUsbWithoutVcom = "Прилад підключається по USB без віртуального COM: потрібен USB–RS-232 перехідник або драйвер віртуального COM від виробника.";
    public const string RecUsbCheckVcom = "USB-підключення: перевірте, що прилад з'являється в Диспетчері пристроїв як «COMn» (драйвер віртуального COM), інакше потрібен USB–RS-232 перехідник.";
    public const string RecFoundExact = "Профіль знайдено: налаштувати прилад у коннекторі й виконати пробний обмін (команда test).";
    public const string RecFoundSimilar = "Профіль підібрано за схожістю назви: підтвердіть модель на місці, потім виконайте пробний обмін.";
    public const string ErrNoHeader = "Файл має містити заголовок і хоча б один прилад";
    public const string ErrNoNameColumn = "Не знайдено колонку з назвою або моделлю приладу (name / model / прилад / назва)";
    public const string ErrNoDevices = "У файлі немає жодного приладу";

    public const string CsvTemplate = "name;manufacturer;code;interface;virtual_com;serial;qty;protocol;notes\n" +
                                      "Sysmex XS-1000i;Sysmex;;RS232;;SN-0001;1;ASTM;гематологічний аналізатор\n" +
                                      "Cobas 111;Roche;;USB;yes;SN-0002;1;ASTM;USB через віртуальний COM\n" +
                                      "Невідомий аналізатор;Виробник;;USB;unknown;SN-0003;1;;\n";

    private static readonly string[][] Aliases =
    {
        new[] { "name", "model", "прилад", "назва", "модель", "аналізатор" },
        new[] { "manufacturer", "vendor", "виробник" },
        new[] { "code", "profile", "профіль", "код" },
        new[] { "interface", "connection", "інтерфейс", "підключення", "порт" },
        new[] { "virtual_com", "vcom", "usbvcom", "віртуальнийcom", "віртуальний_com", "віртуальний com" },
        new[] { "serial", "serialnumber", "серійний", "серійнийномер", "sn" },
        new[] { "qty", "quantity", "кількість", "к-сть" },
        new[] { "protocol", "протокол" },
        new[] { "notes", "note", "примітка", "коментар" }
    };

    private static string Key(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>Розбір CSV переліку приладів. Обов'язкова колонка — назва/модель.</summary>
    public static List<FleetDevice> ParseCsv(string content)
    {
        content = (content ?? "").TrimStart('﻿');
        var firstLine = content.Split('\n', 2)[0];
        var sep = firstLine.Contains(';') ? ';' : firstLine.Contains('\t') ? '\t' : ',';
        var rows = Split(content, sep);
        if (rows.Count < 2) throw new FormatException(ErrNoHeader);
        var header = rows[0].Select(Key).ToList();
        var index = new int[Aliases.Length];
        for (var f = 0; f < Aliases.Length; f++)
        {
            var keys = Aliases[f].Select(Key).ToHashSet();
            index[f] = header.FindIndex(h => keys.Contains(h));
        }
        if (index[0] < 0) throw new FormatException(ErrNoNameColumn);
        var list = new List<FleetDevice>();
        for (var r = 1; r < rows.Count; r++)
        {
            string? Cell(int f) => index[f] >= 0 && index[f] < rows[r].Count && rows[r][index[f]].Trim().Length > 0 ? rows[r][index[f]].Trim() : null;
            var name = Cell(0);
            if (name == null) continue;
            var d = new FleetDevice
            {
                Line = r + 1, Name = name, Manufacturer = Cell(1), Code = Cell(2), Interface = NormalizeInterface(Cell(3)), VirtualCom = NormalizeYesNo(Cell(4)),
                Serial = Cell(5), Quantity = int.TryParse(Cell(6), out var q) && q > 0 ? q : 1, Protocol = Cell(7), Notes = Cell(8)
            };
            list.Add(d);
        }
        if (list.Count == 0) throw new FormatException(ErrNoDevices);
        return list;
    }

    private static List<List<string>> Split(string text, char sep)
    {
        var records = new List<List<string>>(); var cur = new List<string>(); var sb = new StringBuilder(); var q = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (q) { if (ch == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(ch); continue; }
            if (ch == '"') q = true;
            else if (ch == sep) { cur.Add(sb.ToString()); sb.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                cur.Add(sb.ToString()); sb.Clear();
                if (cur.Any(c => c.Trim().Length > 0)) records.Add(cur);
                cur = new List<string>();
            }
            else sb.Append(ch);
        }
        cur.Add(sb.ToString());
        if (cur.Any(c => c.Trim().Length > 0)) records.Add(cur);
        return records;
    }

    public static string? NormalizeInterface(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var k = raw.Trim().ToUpperInvariant();
        if (k.Contains("USB")) return "USB";
        if (k.Contains("232") || k.Contains("COM") || k.Contains("RS")) return "RS232";
        if (k.Contains("LAN") || k.Contains("ETH") || k.Contains("TCP") || k.Contains("МЕРЕЖ")) return "LAN";
        if (k.Contains("FILE") || k.Contains("ФАЙЛ")) return "FILE";
        if (k is "NONE" or "НЕМАЄ" or "-") return "NONE";
        return k;
    }

    private static string NormalizeYesNo(string? raw)
    {
        var k = (raw ?? "").Trim().ToLowerInvariant();
        return k is "yes" or "y" or "так" or "true" or "1" ? "yes" : k is "no" or "n" or "ні" or "false" or "0" ? "no" : "unknown";
    }

    private static string Norm(string? s) => AnalyzerProfileCatalog.NormalizeCode(s ?? "").Replace(".", "").Replace("/", "");

    private static HashSet<string> Tokens(string? s) =>
        (s ?? "").ToUpperInvariant().Split(new[] { ' ', '-', '_', '/', '.', ',', '(', ')' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Replace('С', 'C')).Where(t => t.Length >= 2).ToHashSet();

    /// <summary>Підбирає профіль для приладу: за кодом, потім за збігом назви/моделі. Повертає профіль і оцінку 0–100 (мінімум 50).</summary>
    public static (AnalyzerTypeProfile? Profile, int Score) Match(FleetDevice device, AnalyzerProfileCatalog catalog)
    {
        if (device.Code != null && catalog.GetByCode(device.Code) is { } byCode) return (byCode, 100);
        var deviceNorm = Norm(device.Name);
        var deviceTokens = Tokens(device.Name);
        if (device.Manufacturer != null) deviceTokens.UnionWith(Tokens(device.Manufacturer));
        AnalyzerTypeProfile? best = null; var bestScore = 0;
        foreach (var p in catalog.All.Where(x => x.IsActive))
        {
            var codeNorm = Norm(p.Code); var nameNorm = Norm(p.Name);
            var score = 0;
            if (deviceNorm.Length > 0 && (deviceNorm == codeNorm || deviceNorm == nameNorm)) score = 100;
            else if (codeNorm.Length >= 4 && deviceNorm.Contains(codeNorm)) score = 85;
            else if (nameNorm.Length >= 4 && deviceNorm.Contains(nameNorm)) score = 80;
            else if (deviceNorm.Length >= 5 && (codeNorm.Contains(deviceNorm) || nameNorm.Contains(deviceNorm))) score = 70;
            else
            {
                var pt = Tokens(p.Code); pt.UnionWith(Tokens(p.Name));
                // збіг моделі: токен з цифрами спільний (напр. «411», «XS-1000I») — сильний сигнал; лише виробник без моделі збігом не вважається
                var common = deviceTokens.Intersect(pt).ToList();
                if (common.Any(t => t.Any(char.IsDigit) && t.Length >= 3)) score = 60 + Math.Min(20, common.Count * 5);
            }
            if (score > bestScore) { bestScore = score; best = p; }
        }
        return bestScore >= 50 ? (best, bestScore) : (null, 0);
    }

    public static List<FleetResult> Evaluate(IEnumerable<FleetDevice> devices, AnalyzerProfileCatalog? catalog = null)
    {
        catalog ??= AnalyzerProfileCatalog.Default;
        var result = new List<FleetResult>();
        foreach (var d in devices)
        {
            var (profile, score) = Match(d, catalog);
            var usb = d.Interface == "USB";
            var vcom = usb && d.VirtualCom != "yes";
            var r = new FleetResult
            {
                Line = d.Line, Name = d.Name, Manufacturer = d.Manufacturer, Interface = d.Interface, Serial = d.Serial, Quantity = d.Quantity,
                ProfileCode = profile?.Code, ProfileName = profile?.Name, ExchType = profile?.ExchType, ParserKind = profile?.ParserKind, MatchScore = score, NeedsUsbVcom = vcom
            };
            if (profile == null)
            {
                r.Status = NoProfile;
                r.Recommendation = RecNoProfile + (vcom ? RecVcomSuffix : "");
            }
            else if (vcom)
            {
                r.Status = NeedsUsbVcom;
                r.Recommendation = d.VirtualCom == "no" ? RecUsbWithoutVcom : RecUsbCheckVcom;
            }
            else
            {
                r.Status = ProfileFound;
                r.Recommendation = score >= 85 ? RecFoundExact : RecFoundSimilar;
            }
            result.Add(r);
        }
        return result;
    }

    public static string ToCsv(IEnumerable<FleetResult> rows)
    {
        static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder("line;name;manufacturer;interface;serial;qty;status;profile_code;profile_name;exch_type;needs_usb_vcom;recommendation\n");
        foreach (var r in rows)
            sb.Append(string.Join(';', new[] { r.Line.ToString(), Q(r.Name), Q(r.Manufacturer), Q(r.Interface), Q(r.Serial), r.Quantity.ToString(), r.Status, Q(r.ProfileCode), Q(r.ProfileName), Q(r.ExchType), r.NeedsUsbVcom ? "yes" : "no", Q(r.Recommendation) })).Append('\n');
        return sb.ToString();
    }
}

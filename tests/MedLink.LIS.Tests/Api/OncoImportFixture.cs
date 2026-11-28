// Мала синтетична фікстура вивантаження Онкоцентру для тестів імпорту довідників (жодних реальних даних).
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Services.Integ.Onco;

namespace MedLink.LIS.Tests.Api;

internal static class OncoImportFixture
{
    private static readonly JsonSerializerOptions Opts = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static byte[] Bytes(object o) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o, Opts));

    private static object Profile(int id, string name, int gender, int? genderId, int? from, int? to) =>
        new { norm_id = id, norm_name = name, is_gender = gender, gender_id = genderId, is_age = 1, norm_year_from = from, norm_year_to = to };

    /// <summary>Локальні послуги аналізаторів: sfx робить усі коди унікальними в межах спільної тестової бази.</summary>
    public static byte[] LocalJson(string sfx, bool badNorm = true, string altName = "Аланінамінотрансфераза")
    {
        var b = Base(sfx);
        var services = new object[]
        {
            new { service_id = b + 1, service_code = "", service_name = $"Біохімія печінки {sfx}", service_group_name = "Respons", parent_group_name = "Біохімія", is_active = 1, biomaterial_type_name = $"Сироватка {sfx}", tube_type_name = $"Червона {sfx}" },
            new { service_id = b + 2, service_code = $"SVC_{sfx}", service_name = $"Загальний аналіз сечі {sfx}", service_group_name = "Сеча", parent_group_name = "Клінічні", is_active = 1 },
            new { service_id = b + 3, service_code = "", service_name = "", service_group_name = "Порожня", is_active = 1 }
        };
        var attrs = new List<object>
        {
            new { service_attribute_id = 11, service_id = b + 1, attribute_order = 1, attribute_id = b + 101, attribute_code = $"ALT{sfx}", attribute_name = altName, attribute_type_id = 1, unit_measure = "U/L" },
            new { service_attribute_id = 12, service_id = b + 1, attribute_order = 2, attribute_id = b + 102, attribute_code = $"ALT{sfx}", attribute_name = altName, attribute_type_id = 1, unit_measure = "mkat/L" },
            new { service_attribute_id = 13, service_id = b + 1, attribute_order = 3, attribute_id = b + 103, attribute_code = "", attribute_name = $"Індекс без коду {sfx}", attribute_type_id = 1, unit_measure = "%" },
            new { service_attribute_id = 14, service_id = b + 1, attribute_order = 4, attribute_id = b + 104, attribute_code = "likar", attribute_name = "Лікар", attribute_type_id = 17 },
            new { service_attribute_id = 21, service_id = b + 2, attribute_order = 1, attribute_id = b + 201, attribute_code = $"kolir{sfx}", attribute_name = "Колір", attribute_type_id = 2, attribute_values = "солом'яний\r\nжовтий" },
            new { service_attribute_id = 22, service_id = b + 2, attribute_order = 2, attribute_id = b + 202, attribute_code = $"nonam{sfx}", attribute_name = "", attribute_type_id = 1 }
        };
        var norms = new List<object>
        {
            new { service_lab_attribute_id = 1001, service_id = b + 1, attribute_id = b + 101, method_id = b + 1, norm_id = 8, norm_name = "Загальна", analyzer_param_code = "ALT", norm_low = 0.0, norm_high = 40.0, norm_text = "0.00 - 40.00", unit_measure = "U/L" },
            new { service_lab_attribute_id = 1002, service_id = b + 1, attribute_id = b + 101, method_id = b + 1, norm_id = 9, norm_name = "Чоловіки", analyzer_param_code = "ALT", norm_low = 0.0, norm_high = 50.0, norm_text = "0.00 - 50.00", unit_measure = "U/L" },
            new { service_lab_attribute_id = 1003, service_id = b + 1, attribute_id = b + 101, method_id = b + 1, norm_id = 12, norm_name = "40-49 років", analyzer_param_code = "ALT", norm_low = 1.0, norm_high = 45.0, norm_text = "1 - 45", unit_measure = "U/L", norm_low_critical = 0.0, norm_high_critical = 500.0 },
            new { service_lab_attribute_id = 1004, service_id = b + 1, attribute_id = b + 101, method_id = b + 1, norm_id = 8, norm_name = "Загальна", analyzer_param_code = "ALT", norm_low = 0.0, norm_high = 40.0, norm_text = "0.00 - 40.00", unit_measure = "U/L" },
            new { service_lab_attribute_id = 1005, service_id = b + 1, attribute_id = b + 101, method_id = b + 1, norm_id = 10, norm_name = "Жінки", analyzer_param_code = "ALT", norm_low = (double?)null, norm_high = (double?)null, norm_text = (string?)null, unit_measure = "U/L" },
            new { service_lab_attribute_id = 1006, service_id = b + 1, attribute_id = b + 103, method_id = b + 2, norm_id = (int?)null, norm_name = (string?)null, analyzer_param_code = "IDX", norm_low = 0.0, norm_high = 1.0, norm_text = "0 - 1", unit_measure = "%" },
            new { service_lab_attribute_id = 1007, service_id = b + 1, attribute_id = b + 104, method_id = b + 1, norm_id = 8, norm_name = "Загальна", analyzer_param_code = "DOC", norm_low = 0.0, norm_high = 1.0, norm_text = "0 - 1", unit_measure = "" }
        };
        if (badNorm) norms.Add(new { service_lab_attribute_id = 1008, service_id = b + 1, attribute_id = b + 103, method_id = b + 2, norm_id = 8, norm_name = "Загальна", analyzer_param_code = "IDX", norm_low = 9.0, norm_high = 1.0, norm_text = "9 - 1", unit_measure = "%" });
        return Bytes(new
        {
            analyzers = new object[]
            {
                new { analyzer_id = b + 1, analyzer_name = $"Respons 940 {sfx}", analyzer_type_name = $"Sysmex XS {sfx}", analyzer_mode = "COM", com_port = 3, baudrate = "19200", paritybits = "None", databits = "8", stopbits = "1", is_active = 1, analyzer_config = "{\"protocol_type\":\"ASTM\"}" },
                new { analyzer_id = b + 2, analyzer_name = $"Mindray HL7 {sfx}", analyzer_type_name = $"Mindray HL7 {sfx}", analyzer_mode = "TCP", com_port = 7118, filepath = "127.0.0.1", is_active = 1, analyzer_config = "{\r\n \"protocol_type\": \"HL7\"\r\n}" }
            },
            norm_profiles = new object[] { Profile(8, "Загальна", 0, null, null, 127), Profile(9, "Чоловіки", 1, 1, null, 127), Profile(10, "Жінки", 1, 2, null, 127), Profile(12, "40-49 років", 0, null, 40, 49) },
            biomaterials = new object[] { new { biomaterial_type_id = b + 1, biomaterial_type_name = $"Сироватка {sfx}" } },
            tubes = new object[] { new { tube_type_id = b + 1, tube_type_name = $"Червона {sfx}", tube_type_color = "255", tube_type_volume = "2,6" } },
            services,
            methods = new object[]
            {
                new { service_lab_method_id = b + 1, service_id = b + 1, service_lab_method_code = $"Respons 940 {sfx}", service_lab_method_name = $"Respons 940 {sfx}" },
                new { service_lab_method_id = b + 2, service_id = b + 1, service_lab_method_name = $"Невідомий прилад {sfx}" }
            },
            attributes = attrs,
            norms
        });
    }

    /// <summary>Послуги eHealth: одна з показником і однозначним LOINC, одна без показників зі спостереженнями, дубль за кодом.</summary>
    public static byte[] EhealthJson(string sfx)
    {
        var codeA = $"A{sfx}1"; var codeB = $"B{sfx}2";
        return Bytes(new
        {
            services = new object[]
            {
                new { service_id = 501, service_code = codeA, service_name = $"Загальний білок {sfx}", service_eh_id = "11111111-1111-4111-8111-111111111111", service_group_name = "Лабораторні дослідження", is_active = 1 },
                new { service_id = 502, service_code = codeA, service_name = $"Загальний білок {sfx}", service_eh_id = "11111111-1111-4111-8111-111111111111", service_group_name = "Інше", is_active = 1 },
                new { service_id = 503, service_code = codeB, service_name = $"Імуноглобуліни {sfx}", service_eh_id = "22222222-2222-4222-8222-222222222222", service_group_name = "Лабораторні дослідження", is_active = 1 }
            },
            attributes = new object[] { new { service_attribute_id = 601, service_id = 501, attribute_order = 1, attribute_id = 701, attribute_code = $"TP{sfx}", attribute_name = $"Загальний білок {sfx}", attribute_type_id = 1, unit_measure = "g/L" } },
            norms = new object[] { new { service_lab_attribute_id = 801, service_id = 501, attribute_id = 701, norm_id = 8, norm_name = "Загальна", analyzer_param_code = "TP", norm_low = 64.0, norm_high = 83.0, norm_text = "64 - 83", unit_measure = "g/L" } },
            norm_profiles = new object[] { Profile(8, "Загальна", 0, null, null, 127) },
            loinc_observations_mapping = new object[]
            {
                new { service_code = codeA, service_eh_id = "11111111-1111-4111-8111-111111111111", obs_code = "2885-2", obcervation_name = "Білок [Маса/об'єм] у сироватці", obcervation_units = "g/L", obcervation_val_min = 0.0, obcervation_val_max = 200.0, dictionary_name = "eHealth/LOINC/LL1-1" },
                new { service_code = codeA, service_eh_id = "11111111-1111-4111-8111-111111111111", obs_code = "2885-2", obcervation_name = "Білок [Маса/об'єм] у сироватці", obcervation_units = "g/L" },
                new { service_code = codeB, service_eh_id = "22222222-2222-4222-8222-222222222222", obs_code = $"{sfx}-1", obcervation_name = "IgG, якісно", obcervation_units = "", obcervation_values = "позитивний\nнегативний" },
                new { service_code = codeB, service_eh_id = "22222222-2222-4222-8222-222222222222", obs_code = $"{sfx}-2", obcervation_name = "IgM, кількісно", obcervation_units = "IU/mL", obcervation_val_min = 0.0 }
            }
        });
    }

    public static OncoPackage Local(string sfx, bool badNorm = true, string altName = "Аланінамінотрансфераза") => OncoPackage.Parse("local", LocalJson(sfx, badNorm, altName));
    public static OncoPackage Ehealth(string sfx) => OncoPackage.Parse("ehealth", EhealthJson(sfx));
    public static string Sfx() => Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
    /// <summary>Зсув числових ідентифікаторів, щоб згенеровані коди (ONCO_S…, ONCO_A…, ONCO_n) не збігалися між тестами спільної бази.</summary>
    public static int Base(string sfx) => Convert.ToInt32(sfx, 16) * 1000;
}

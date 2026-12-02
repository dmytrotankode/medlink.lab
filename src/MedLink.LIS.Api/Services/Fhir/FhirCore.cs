// Інтерфейс HL7 FHIR R4: параметри (секція Lab:Fhir), системи ідентифікаторів і кодів, UCUM, серіалізація Firely SDK, OperationOutcome.
using System.Text;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using Hl7.Fhir.Validation;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Services.Fhir;

/// <summary>Параметри FHIR-інтерфейсу (Lab:Fhir).</summary>
public sealed class FhirOptions
{
    public const string SectionName = "Lab:Fhir";
    /// <summary>Зовнішня адреса FHIR-ендпоїнта (напр. https://lab.example.ua/lab-v2/fhir/r4); порожньо — з Lab:PublicBaseUrl або із запиту.</summary>
    public string? PublicBaseUrl { get; set; }
    public int DefaultPageSize { get; set; } = 20;
    public int MaxPageSize { get; set; } = 100;
    /// <summary>Хости приймачів підписок у внутрішній мережі закладу, яким адміністратор явно довіряє (МІС у локальній мережі). Інші приватні адреси заборонені.</summary>
    public List<string> TrustedHosts { get; set; } = new();
    /// <summary>Дозволити http (без TLS) для приймачів підписок; типово — лише https (або Lab:Webhooks:AllowHttp).</summary>
    public bool? AllowHttp { get; set; }
    public int MaxAttempts { get; set; } = 8;
    public int BackoffBaseSeconds { get; set; } = 30;
    public int BackoffMaxSeconds { get; set; } = 3600;
    public int PollIntervalSeconds { get; set; } = 10;
    public bool? WorkerEnabled { get; set; }
    public TimeSpan RetryDelay(int attempt) => TimeSpan.FromSeconds(Math.Min((double)BackoffMaxSeconds, BackoffBaseSeconds * Math.Pow(2, Math.Max(0, attempt - 1))));
}

/// <summary>Зовнішня адреса FHIR-ендпоїнта: Lab:Fhir:PublicBaseUrl → Lab:PublicBaseUrl + /fhir/r4 → адреса запиту.</summary>
public sealed class FhirBaseUrl
{
    private readonly IConfiguration _cfg;
    private readonly FhirOptions _options;
    public FhirBaseUrl(IConfiguration cfg, FhirOptions options) { _cfg = cfg; _options = options; }

    public string Resolve(HttpRequest? request)
    {
        if (!string.IsNullOrWhiteSpace(_options.PublicBaseUrl)) return _options.PublicBaseUrl.Trim().TrimEnd('/');
        var lab = _cfg["Lab:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(lab)) return lab.Trim().TrimEnd('/') + "/fhir/r4";
        if (request != null) return $"{request.Scheme}://{request.Host}{request.PathBase}/fhir/r4";
        return "http://localhost/fhir/r4";
    }
}

/// <summary>Системи ідентифікаторів і кодів. Ідентифікатори ЄСОЗ — за мотивами NamingSystem eHealth (РНОКПП, ЄДРПОУ, номер е-направлення).</summary>
public static class FhirSystems
{
    public const string LisBase = "https://medlink.ua/fhir/lis";
    public const string PatientId = LisBase + "/sid/patient";
    public const string OrderNumber = LisBase + "/sid/order-number";
    public const string Barcode = LisBase + "/sid/barcode";
    public const string Employee = LisBase + "/sid/employee";
    public const string TestCode = LisBase + "/CodeSystem/lab-test";
    public const string ProfileCode = LisBase + "/CodeSystem/lab-profile";
    public const string Biomaterial = LisBase + "/CodeSystem/biomaterial";
    public const string TubeType = LisBase + "/CodeSystem/tube-type";

    public const string Rnokpp = "http://e-health.gov.ua/fhir/sid/rnokpp";
    public const string EhealthPerson = "http://e-health.gov.ua/fhir/sid/person";
    public const string Edrpou = "http://e-health.gov.ua/fhir/sid/edrpou";
    public const string EhealthReferral = "http://e-health.gov.ua/fhir/sid/service-request";
    public const string EhealthServices = "http://e-health.gov.ua/fhir/CodeSystem/services";

    public const string Loinc = "http://loinc.org";
    public const string Ucum = "http://unitsofmeasure.org";
    public const string Icd10 = "http://hl7.org/fhir/sid/icd-10";
    public const string Interpretation = "http://terminology.hl7.org/CodeSystem/v3-ObservationInterpretation";
    public const string ObservationCategory = "http://terminology.hl7.org/CodeSystem/observation-category";
    public const string DiagnosticService = "http://terminology.hl7.org/CodeSystem/v2-0074";

    /// <summary>Синоніми РНОКПП, які приймаються на вході (МІС часто передають OID або власні URI).</summary>
    public static bool IsRnokpp(string? system) => system is not null && (system == Rnokpp || system.EndsWith("/tax_id", StringComparison.OrdinalIgnoreCase)
        || system.EndsWith("/tax-id", StringComparison.OrdinalIgnoreCase) || system.EndsWith("/rnokpp", StringComparison.OrdinalIgnoreCase) || system == "urn:oid:1.2.804.2.1.1.1.1.1");
}

/// <summary>Відповідність одиниць ЛІС кодам UCUM (найуживаніші одиниці КДЛ). Невідома одиниця передається лише текстом.</summary>
public static class FhirUcum
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ммоль/л"] = "mmol/L", ["mmol/l"] = "mmol/L", ["мкмоль/л"] = "umol/L", ["µmol/l"] = "umol/L", ["umol/l"] = "umol/L", ["нмоль/л"] = "nmol/L", ["nmol/l"] = "nmol/L",
        ["пмоль/л"] = "pmol/L", ["pmol/l"] = "pmol/L", ["моль/л"] = "mol/L", ["г/л"] = "g/L", ["g/l"] = "g/L", ["мг/л"] = "mg/L", ["mg/l"] = "mg/L", ["мкг/л"] = "ug/L", ["нг/л"] = "ng/L",
        ["г/дл"] = "g/dL", ["g/dl"] = "g/dL", ["мг/дл"] = "mg/dL", ["mg/dl"] = "mg/dL", ["нг/мл"] = "ng/mL", ["ng/ml"] = "ng/mL", ["пг/мл"] = "pg/mL", ["pg/ml"] = "pg/mL", ["мкг/мл"] = "ug/mL",
        ["мкг/дл"] = "ug/dL", ["од/л"] = "U/L", ["u/l"] = "U/L", ["од/мл"] = "U/mL", ["ме/л"] = "[IU]/L", ["мо/л"] = "[IU]/L", ["iu/l"] = "[IU]/L", ["ме/мл"] = "[IU]/mL", ["мо/мл"] = "[IU]/mL",
        ["мме/л"] = "m[IU]/L", ["ммо/л"] = "m[IU]/L", ["miu/l"] = "m[IU]/L", ["мкме/мл"] = "u[IU]/mL", ["мкмо/мл"] = "u[IU]/mL", ["uiu/ml"] = "u[IU]/mL", ["мме/мл"] = "m[IU]/mL", ["ммо/мл"] = "m[IU]/mL",
        ["%"] = "%", ["10^9/л"] = "10*9/L", ["10*9/л"] = "10*9/L", ["10^9/l"] = "10*9/L", ["×10^9/л"] = "10*9/L", ["10^12/л"] = "10*12/L", ["10*12/л"] = "10*12/L", ["10^12/l"] = "10*12/L",
        ["×10^12/л"] = "10*12/L", ["10^6/л"] = "10*6/L", ["фл"] = "fL", ["fl"] = "fL", ["пг"] = "pg", ["pg"] = "pg", ["мм/год"] = "mm/h", ["мм/ч"] = "mm/h", ["mm/h"] = "mm/h",
        ["с"] = "s", ["сек"] = "s", ["s"] = "s", ["хв"] = "min", ["мосм/кг"] = "mosm/kg", ["ммоль/добу"] = "mmol/d", ["г/добу"] = "g/d", ["мг/добу"] = "mg/d", ["мл/хв"] = "mL/min",
        ["мл/хв/1,73м2"] = "mL/min/{1.73_m2}", ["мл/хв/1.73м2"] = "mL/min/{1.73_m2}", ["кпа"] = "kPa", ["мм рт.ст."] = "mm[Hg]", ["мг/ммоль"] = "mg/mmol", ["од"] = "{unit}",
        ["inr"] = "{INR}", ["мно"] = "{INR}", ["ratio"] = "{ratio}", ["коеф."] = "{ratio}"
    };

    public static string? Code(string? unit) => string.IsNullOrWhiteSpace(unit) ? null : Map.TryGetValue(unit.Trim().Replace(" ", ""), out var c) || Map.TryGetValue(unit.Trim(), out c) ? c : null;

    public static Quantity Quantity(double value, string? unit)
    {
        var q = new Quantity { Value = (decimal)value, Unit = string.IsNullOrWhiteSpace(unit) ? null : unit };
        var code = Code(unit);
        if (code != null) { q.System = FhirSystems.Ucum; q.Code = code; }
        return q;
    }
}

/// <summary>Помилка FHIR-запиту: повертається як OperationOutcome з кодом HTTP.</summary>
public sealed class FhirException : Exception
{
    public int Status { get; }
    public OperationOutcome.IssueType IssueType { get; }
    public string? Expression { get; }
    public FhirException(int status, OperationOutcome.IssueType type, string message, string? expression = null) : base(message)
    { Status = status; IssueType = type; Expression = expression; }

    public static FhirException Invalid(string message, string? expression = null) => new(400, OperationOutcome.IssueType.Invalid, message, expression);
    public static FhirException NotFound(string type, string id) => new(404, OperationOutcome.IssueType.NotFound, $"Ресурс {type}/{id} не знайдено");
    public static FhirException NotSupported(string message) => new(400, OperationOutcome.IssueType.NotSupported, message);
    public static FhirException Unprocessable(string message, string? expression = null) => new(422, OperationOutcome.IssueType.Processing, message, expression);
    public static FhirException Conflict(string message) => new(409, OperationOutcome.IssueType.BusinessRule, message);
}

public static class FhirJson
{
    public const string ContentType = "application/fhir+json";

    public static string Serialize(Resource r) => r.ToJson();

    /// <summary>Розбір ресурсу з тіла запиту в строгому режимі SDK: помилки синтаксису й структури → 400 з OperationOutcome.</summary>
    public static Resource Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw FhirException.Invalid("Порожнє тіло запиту: очікується ресурс FHIR у форматі JSON");
        try { return FhirJsonDeserializer.STRICT.DeserializeResource(json); }
        catch (DeserializationFailedException ex) { throw new FhirParseException(ex.ToOperationOutcome()); }
        catch (System.Text.Json.JsonException ex) { throw FhirException.Invalid("Некоректний JSON: " + ex.Message); }
    }

    /// <summary>Валідація ресурсу засобами SDK (кардинальність, обов'язкові елементи, формати примітивів, інваріанти).</summary>
    public static List<string> Validate(Base resource)
    {
        var issues = resource.Validate(NarrativeValidationKind.None, null);
        return issues.Select(i => i.Message).ToList();
    }

    public static OperationOutcome Outcome(OperationOutcome.IssueSeverity severity, OperationOutcome.IssueType type, string message, string? expression = null)
    {
        var o = new OperationOutcome();
        var issue = new OperationOutcome.IssueComponent { Severity = severity, Code = type, Diagnostics = message, Details = new CodeableConcept { Text = message } };
        if (expression != null) issue.Expression = new[] { expression };
        o.Issue.Add(issue);
        return o;
    }

    public static async Task<string> ReadBodyAsync(HttpRequest request)
    {
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}

/// <summary>Помилка розбору ресурсу SDK з готовим OperationOutcome.</summary>
public sealed class FhirParseException : Exception
{
    public OperationOutcome Outcome { get; }
    public FhirParseException(OperationOutcome outcome) : base("Ресурс FHIR не відповідає специфікації R4") => Outcome = outcome;
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Services.Ehealth;

public static class EhealthSpecimenContract
{
    public const string StatusAvailable = "available";

    public static List<string> Validate(JsonNode? node)
    {
        var e = new List<string>();
        if (node is not JsonObject sp) { e.Add("$: пакет зразка має бути JSON-об'єктом"); return e; }
        if (!Uuid1.IsV1(Str(sp["id"]))) e.Add("$.id: очікується UUID версії 1 (ТВ 1.1.7)");
        if (!HasCoding(sp["type"])) e.Add("$.type: потрібен тип зразка з eHealth/specimen_types");
        if (Str(sp["status"]) != StatusAvailable) e.Add($"$.status: очікується {StatusAvailable}");
        var col = sp["collection"] as JsonObject;
        if (col == null) e.Add("$.collection: обов'язкове поле");
        else
        {
            if (Str(col["collector"]?["identifier"]?["value"]) == null || Str(col["collector"]?["identifier"]?["type"]?["coding"]?[0]?["code"]) != "employee")
                e.Add("$.collection.collector: потрібне посилання на employee");
            var when = Str(col["collected_date_time"]);
            if (when == null || !when.Contains('T') || !DateTime.TryParse(when, null, System.Globalization.DateTimeStyles.RoundtripKind, out _))
                e.Add("$.collection.collected_date_time: дата-час ISO 8601 (UTC)");
        }
        if (sp["container"] is not JsonArray c || c.Count == 0) e.Add("$.container: потрібна хоча б одна тара з ідентифікатором");
        else for (var i = 0; i < c.Count; i++)
                if (string.IsNullOrWhiteSpace(Str(c[i]?["identifier"]?["value"]))) e.Add($"$.container[{i}].identifier.value: обов'язкове поле (штрихкод)");
        if (sp["request"] is JsonArray rq)
            for (var i = 0; i < rq.Count; i++)
                if (Str(rq[i]?["identifier"]?["type"]?["coding"]?[0]?["code"]) != "service_request" || Str(rq[i]?["identifier"]?["value"]) == null) e.Add($"$.request[{i}]: потрібне посилання на service_request");
        if (sp["parent"] is JsonArray pa)
            for (var i = 0; i < pa.Count; i++)
                if (Str(pa[i]?["identifier"]?["type"]?["coding"]?[0]?["code"]) != "specimen" || Str(pa[i]?["identifier"]?["value"]) == null) e.Add($"$.parent[{i}]: потрібне посилання на specimen");
        return e;
    }

    private static string? Str(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToString()) : null;
    private static bool HasCoding(JsonNode? n) => n?["coding"] is JsonArray a && a.Count > 0 && !string.IsNullOrWhiteSpace(Str(a[0]?["system"])) && !string.IsNullOrWhiteSpace(Str(a[0]?["code"]));
}

public sealed record EhealthSpecimenPackage(string Json, string Hash)
{
    public byte[] Bytes => new UTF8Encoding(false).GetBytes(Json);
}

public static class EhealthSpecimenBuilder
{
    public static (EhealthSpecimenPackage? Package, List<string> Problems) Build(LabOrderSample sample, string specimenId, string? collectorEmployee, string? serviceRequestId,
        string? parentSpecimenId, EhealthOptions options)
    {
        var problems = new List<string>();
        var bioCode = sample.BiomaterialType?.Code;
        string? typeCode = bioCode != null && options.SpecimenTypes.TryGetValue(bioCode, out var mapped) && !string.IsNullOrWhiteSpace(mapped) ? mapped
            : options.Simulated ? (bioCode ?? "MOCK-" + sample.BiomaterialTypeId) : null;
        if (typeCode == null) problems.Add($"проба {sample.Barcode}: тип біоматеріалу «{bioCode ?? sample.BiomaterialTypeId.ToString()}» не зіставлено з eHealth/specimen_types (Ehealth:SpecimenTypes)");
        if (collectorEmployee == null) problems.Add($"проба {sample.Barcode}: не визначено працівника ЄСОЗ, що брав біоматеріал");
        if (sample.CollectedAt == null) problems.Add($"проба {sample.Barcode}: не зафіксовано час забору");
        if (string.IsNullOrWhiteSpace(sample.Barcode)) problems.Add("проба без штрихкоду");
        if (problems.Count > 0) return (null, problems);

        var container = new JsonObject { ["identifier"] = new JsonObject { ["value"] = sample.Barcode } };
        if (!string.IsNullOrWhiteSpace(sample.TubeType?.Code)) container["type"] = EhealthRef.Coding("eHealth/specimen_container_types", sample.TubeType!.Code);
        var sp = new JsonObject
        {
            ["id"] = specimenId,
            ["status"] = EhealthSpecimenContract.StatusAvailable,
            ["type"] = EhealthRef.Coding("eHealth/specimen_types", typeCode!, sample.BiomaterialType?.Name),
            ["collection"] = new JsonObject
            {
                ["collector"] = EhealthRef.Identifier("employee", collectorEmployee!),
                ["collected_date_time"] = EhealthPackageBuilder.Iso(sample.CollectedAt!.Value)
            },
            ["container"] = new JsonArray(container)
        };
        if (sample.VolumeMl is { } ml && ml > 0)
            sp["collection"]!["quantity"] = new JsonObject { ["value"] = ml, ["unit"] = "mL", ["system"] = "eHealth/ucum/units", ["code"] = "mL" };
        if (serviceRequestId != null) sp["request"] = new JsonArray(EhealthRef.Identifier("service_request", serviceRequestId));
        if (parentSpecimenId != null) sp["parent"] = new JsonArray(EhealthRef.Identifier("specimen", parentSpecimenId));

        var errors = EhealthSpecimenContract.Validate(sp);
        if (errors.Count > 0) return (null, errors.Select(x => $"проба {sample.Barcode}, схема зразка: {x}").ToList());
        var json = sp.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return (new EhealthSpecimenPackage(json, Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(json))).ToLowerInvariant()), problems);
    }
}

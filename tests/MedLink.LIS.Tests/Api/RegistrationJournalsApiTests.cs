using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

public class RegistrationJournalsApiTests : IClassFixture<LisApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public RegistrationJournalsApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private async Task<string> CreateJournalAsync(string code, string kind, string mask = "{yyyy}-{seq6}", string reset = "YEAR")
    {
        var j = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Lab}/registration-journals", new { code, name = $"Журнал {code}", kind, numberMask = mask, resetPeriod = reset, formBasis = "за змістом ф. 250/о" }));
        return j["id"]!.GetValue<string>();
    }

    private async Task<string> NewOrderAsync(string test = "GLU")
    {
        var o = await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Lab}/orders", new { patientId = "0b000000-0000-0000-0000-000000000003", testIds = new[] { test } }));
        return o["id"]!.GetValue<string>();
    }

    [Fact]
    public async Task Order_is_registered_automatically_with_gapless_unique_numbers_under_parallel_load()
    {
        var journalId = await CreateJournalAsync("T-REF-1", "REFERRALS");
        var admin = _f.As(DemoDataSeeder.Admin);

        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => NewOrderAsync()));
        var page = await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={journalId}&pageSize=100"));
        var items = page["items"]!.AsArray();
        Assert.Equal(8, items.Count);
        var seqs = items.Select(i => i!["sequenceValue"]!.GetValue<long>()).OrderBy(x => x).ToList();
        Assert.Equal(Enumerable.Range(1, 8).Select(x => (long)x), seqs);
        Assert.Equal(8, items.Select(i => i!["regNumber"]!.GetValue<string>()).Distinct().Count());
        Assert.All(items, i => Assert.Matches(@"^\d{4}-\d{6}$", i!["regNumber"]!.GetValue<string>()));

        // номер видно для замовлення
        var reg = await Json(await admin.GetAsync($"{Lab}/orders/{ids[0]}/registrations"));
        Assert.Contains(reg.AsArray(), r => r!["journalId"]!.GetValue<string>() == journalId);

        // повторного запису для того самого замовлення немає
        var again = await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={journalId}&search={items[0]!["orderNumber"]!.GetValue<string>()}"));
        Assert.Single(again["items"]!.AsArray());
    }

    [Fact]
    public async Task Each_journal_has_its_own_sequence_and_period_filter_works()
    {
        var a = await CreateJournalAsync("T-REF-A", "REFERRALS", "A{seq4}", "NEVER");
        var b = await CreateJournalAsync("T-REF-B", "REFERRALS", "B-{yy}-{seq}", "YEAR");
        await NewOrderAsync();
        var admin = _f.As(DemoDataSeeder.Admin);
        var ea = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={a}")))["items"]![0]!;
        var eb = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={b}")))["items"]![0]!;
        Assert.Equal("A0001", ea["regNumber"]!.GetValue<string>());
        Assert.Equal($"B-{DateTime.UtcNow:yy}-1", eb["regNumber"]!.GetValue<string>());

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var inRange = await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={a}&from={today}&to={today}"));
        Assert.Single(inRange["items"]!.AsArray());
        var past = await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={a}&from=2020-01-01&to=2020-01-31"));
        Assert.Empty(past["items"]!.AsArray());

        var bad = await admin.PostAsJsonAsync($"{Lab}/registration-journals", new { code = "T-REF-A", name = "Дубль", kind = "REFERRALS", numberMask = "{seq}", resetPeriod = "YEAR" });
        Assert.Equal(HttpStatusCode.Conflict, bad.StatusCode);
        var noSeq = await admin.PostAsJsonAsync($"{Lab}/registration-journals", new { code = "T-BAD", name = "Без номера", kind = "REFERRALS", numberMask = "X", resetPeriod = "YEAR" });
        Assert.Equal(HttpStatusCode.BadRequest, noSeq.StatusCode);
    }

    [Fact]
    public async Task Entries_are_never_deleted_only_corrected_with_a_reason()
    {
        var journalId = await CreateJournalAsync("T-REF-C", "REFERRALS");
        await NewOrderAsync();
        var admin = _f.As(DemoDataSeeder.Admin);
        var entry = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={journalId}")))["items"]![0]!;
        var id = entry["id"]!.GetValue<string>();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Lab}/registration-journal-entries/{id}/corrections", new { patientName = "Інше", reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Lab}/registration-journal-entries/{id}/corrections", new { reason = "Помилка в прізвищі" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Lab}/registration-journal-entries/{id}/corrections", new { patientName = "Х", reason = "Помилка" })).StatusCode);

        var c = await Json(await admin.PostAsJsonAsync($"{Lab}/registration-journal-entries/{id}/corrections", new { patientName = "Виправлене Прізвище", reason = "Помилка в прізвищі" }));
        Assert.Equal(id, c["correctsEntryId"]!.GetValue<string>());
        Assert.Equal("CORRECTION", c["sourceKind"]!.GetValue<string>());
        Assert.Equal(2, c["sequenceValue"]!.GetValue<long>());

        var all = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={journalId}")))["items"]!.AsArray();
        Assert.Equal(2, all.Count);
        var original = all.First(i => i!["id"]!.GetValue<string>() == id)!;
        Assert.True(original["isCorrected"]!.GetValue<bool>());
        Assert.Equal(entry["patientName"]!.GetValue<string>(), original["patientName"]!.GetValue<string>());

        var del = await admin.DeleteAsync($"{Lab}/registration-journal-entries/{id}");
        Assert.True(del.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Qc_and_results_journals_receive_entries_and_pdf_is_printable()
    {
        var qcJournal = await CreateJournalAsync("T-QC-1", "QC", "{yy}/{seq5}");
        var resJournal = await CreateJournalAsync("T-RES-1", "SECTION_RESULTS");
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);

        var qc = await Json(await tech.PostAsJsonAsync($"{Lab}/qc/results", new { qcMaterialId = "09c00000-0000-0000-0000-000000000003", testCode = "GLU", measuredValue = 4.2 }));
        Assert.False(qc["isRejection"]!.GetValue<bool>());
        var qcEntry = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={qcJournal}")))["items"]![0]!;
        Assert.Matches(@"^\d{2}/\d{5}$", qcEntry["regNumber"]!.GetValue<string>());
        Assert.Contains("у межах", qcEntry["resultsText"]!.GetValue<string>());
        // у журналі — назва показника, а не код (правило B1)
        Assert.NotEqual("GLU", qcEntry["testsText"]!.GetValue<string>());
        Assert.DoesNotContain("GLU", qcEntry["testsText"]!.GetValue<string>());

        var registrar = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var courier = _f.As(DemoDataSeeder.Courier);
        var order = await Json(await registrar.PostAsJsonAsync($"{Lab}/orders", new { patientId = "0b000000-0000-0000-0000-000000000003", doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), testIds = new[] { "GLU" } }));
        var orderId = order["id"]!.GetValue<string>();
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await Json(await nurse.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        var manifest = await Json(await courier.PostAsJsonAsync($"{Lab}/logistics/manifests", new { originDepartmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), destinationDepartmentId = _f.DivisionId(DemoDataSeeder.DeptCode), courierName = "Ткаченко", temperatureDispatch = 5.0, barcodes = new[] { barcode } }));
        await Json(await tech.PostAsJsonAsync($"{Lab}/logistics/manifests/{manifest["id"]}/receive", new { temperatureReceipt = 5.0, receivedBarcodes = new[] { barcode } }));
        var detail = await Json(await admin.GetAsync($"{Lab}/orders/{orderId}"));
        var testId = detail["tests"]![0]!["id"]!.GetValue<string>();
        var row = await Json(await tech.PutAsJsonAsync($"{Lab}/results/{testId}", new { numericValue = 5.2 }));
        Assert.Equal("RESULTED", row["status"]!.GetValue<string>());
        row = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/results/{testId}/verify", new { }));
        Assert.Equal("VERIFIED", row["status"]!.GetValue<string>());

        var resEntries = (await Json(await admin.GetAsync($"{Lab}/registration-journal-entries?journalId={resJournal}")))["items"]!.AsArray();
        Assert.Single(resEntries);
        Assert.Contains("5.2", resEntries[0]!["resultsText"]!.GetValue<string>());
        Assert.DoesNotContain("GLU", resEntries[0]!["testsText"]!.GetValue<string>());
        Assert.Equal(detail["orderNumber"]!.GetValue<string>(), resEntries[0]!["orderNumber"]!.GetValue<string>());

        foreach (var url in new[]
                 {
                     $"{Lab}/registration-journals/{resJournal}/print",
                     $"{Lab}/registration-journals/{qcJournal}/print?from={DateTime.UtcNow:yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}",
                     $"{Lab}/registration-journals/{resJournal}/print?date={DateTime.UtcNow:yyyy-MM-dd}&shiftFromHour=0&shiftToHour=24"
                 })
        {
            var resp = await admin.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal("application/pdf", resp.Content.Headers.ContentType!.MediaType);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
    }
}

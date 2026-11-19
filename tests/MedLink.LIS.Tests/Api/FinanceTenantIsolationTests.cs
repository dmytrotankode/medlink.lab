using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FinanceTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public FinanceTenantIsolationTests(LisApiFactory f) => _f = f;

    private const string SharedRegisterCode = "CR-FIN-01";
    private const string SharedShiftNumber = "SH-FIN-000001";
    private const string SharedExportNumber = "FX-FIN-000001";

    private sealed record FinanceRows(string EmployeeId, string DepartmentId, DateTime CreatedOn, DateTime ModifiedOn,
        string RegisterId, string RegisterName, string RegisterFiscalNumber,
        string ShiftId, string ShiftZReportJson, string ShiftNote,
        string ExportId, string ExportPayloadJson, string ExportExternalRef, string ExportNote);

    private static readonly TestTenantValues TenantFirst = new(
        "0a1f0000-0000-4000-8000-000000000001", "Лабораторія фінансів А", "0d1f0000-0000-4000-8000-000000000001", "м. Київ, вул. Касова, 1", "+380441000061",
        "0e1f0000-0000-4000-8000-000000000001", "test-user-finance-tenant-a", "0f1f0000-0000-4000-8000-000000000001", "Касова", "Олена", "Миколаївна",
        new DateTime(1987, 2, 14, 0, 0, 0, DateTimeKind.Utc), "F", "3100000061", "+380501000061", "finance-a@example.com", "м. Київ", "Касирка тенанта А",
        new DateTime(2022, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Касир", "CERT-FIN-A-0001", new Guid("0c1f0000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a1f0000-0000-4000-8000-000000000002", "Лабораторія фінансів Б", "0d1f0000-0000-4000-8000-000000000002", "м. Львів, вул. Касова, 2", "+380322000062",
        "0e1f0000-0000-4000-8000-000000000002", "test-user-finance-tenant-b", "0f1f0000-0000-4000-8000-000000000002", "Касовий", "Андрій", "Олегович",
        new DateTime(1983, 7, 21, 0, 0, 0, DateTimeKind.Utc), "M", "3100000062", "+380501000062", "finance-b@example.com", "м. Львів", "Касир тенанта Б",
        new DateTime(2021, 5, 24, 0, 0, 0, DateTimeKind.Utc), "Касир", "CERT-FIN-B-0002", new Guid("0c1f0000-0000-4000-8000-000000000002"));

    private static readonly FinanceRows RowsFirst = new("0e1f0000-0000-4000-8000-000000000001", "0d1f0000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        "0c1f1000-0000-4000-8000-000000000001", "Каса реєстратури, тенант А", "CR-FIN-FN-A",
        "0c1f2000-0000-4000-8000-000000000001", "{\"zReport\":17,\"cash\":2450.50,\"tenant\":\"А\"}", "Зміну закрито без розбіжностей, тенант А",
        "0c1f3000-0000-4000-8000-000000000001", "{\"charges\":12,\"payments\":9,\"tenant\":\"А\"}", "FX-FIN-EXT-A", "Пакет за першу половину листопада, тенант А");

    private static readonly FinanceRows RowsSecond = new("0e1f0000-0000-4000-8000-000000000002", "0d1f0000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        "0c1f1000-0000-4000-8000-000000000002", "Каса реєстратури, тенант Б", "CR-FIN-FN-B",
        "0c1f2000-0000-4000-8000-000000000002", "{\"zReport\":17,\"cash\":2450.50,\"tenant\":\"Б\"}", "Зміну закрито без розбіжностей, тенант Б",
        "0c1f3000-0000-4000-8000-000000000002", "{\"charges\":12,\"payments\":9,\"tenant\":\"Б\"}", "FX-FIN-EXT-B", "Пакет за першу половину листопада, тенант Б");

    private async Task WriteRowsAsync(string tenantId, FinanceRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.CashRegisters.Add(new LabCashRegister
            {
                Id = rows.RegisterId, Code = SharedRegisterCode, Name = rows.RegisterName, FiscalMode = "PRRO", FiscalNumber = rows.RegisterFiscalNumber,
                AdapterCode = "MANUAL", DepartmentId = rows.DepartmentId, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.CashShifts.Add(new LabCashShift
            {
                Id = rows.ShiftId, RegisterId = rows.RegisterId, Number = SharedShiftNumber, Status = "CLOSED",
                OpenedAt = new DateTime(2026, 11, 18, 8, 0, 0, DateTimeKind.Utc), OpenedById = rows.EmployeeId, OpeningCash = 500.00m,
                ClosedAt = new DateTime(2026, 11, 18, 18, 0, 0, DateTimeKind.Utc), ClosedById = rows.EmployeeId, ClosingCashActual = 2450.50m,
                ZReportNumber = 17, ZReportJson = rows.ShiftZReportJson, Note = rows.ShiftNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.FinanceExports.Add(new LabFinanceExport
            {
                Id = rows.ExportId, Number = SharedExportNumber, PeriodFrom = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodTo = new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc), Status = "CONFIRMED", ChargesCount = 12, PaymentsCount = 9,
                ChargesAmount = 8640.00m, PaymentsAmount = 7210.50m, PayloadJson = rows.ExportPayloadJson,
                SentAt = new DateTime(2026, 11, 16, 9, 0, 0, DateTimeKind.Utc), ConfirmedAt = new DateTime(2026, 11, 16, 9, 30, 0, DateTimeKind.Utc),
                ExternalRef = rows.ExportExternalRef, Note = rows.ExportNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(FinanceRows rows) => Lines(
        ("lab_cash_register", new[] { rows.RegisterName }),
        ("lab_cash_shift", new[] { rows.ShiftNote + " / " + SharedShiftNumber }),
        ("lab_finance_export", new[] { rows.ExportExternalRef + " / " + SharedExportNumber }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_cash_register", await db.CashRegisters.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_cash_shift", await db.CashShifts.AsNoTracking().Select(x => x.Note! + " / " + x.Number).ToListAsync()),
            ("lab_finance_export", await db.FinanceExports.AsNoTracking().Select(x => x.ExternalRef! + " / " + x.Number).ToListAsync())));
    }

    private static async Task<List<string>> InTenantAsync(NpgsqlConnection connection, string tenantId, string sql)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("tenant", tenantId);
            await set.ExecuteNonQueryAsync();
        }
        var values = new List<string>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) values.Add(reader.GetValue(0).ToString()!);
        await transaction.CommitAsync();
        return values;
    }

    private static async Task<List<string>> ReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_cash_register", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_cash_register")),
        ("lab_cash_shift", await InTenantAsync(connection, tenantId, "SELECT note || ' / ' || number FROM lab_cash_shift")),
        ("lab_finance_export", await InTenantAsync(connection, tenantId, "SELECT external_ref || ' / ' || number FROM lab_finance_export")));

    [Fact]
    public async Task Finance_rows_written_in_one_tenant_are_not_visible_in_the_other()
    {
        var pair = await _f.CreateTenantPairAsync(TenantFirst, TenantSecond);
        await WriteRowsAsync(pair.First.TenantId, RowsFirst);
        await WriteRowsAsync(pair.Second.TenantId, RowsSecond);

        await using var connection = new NpgsqlConnection(_f.AppConnectionString);
        await connection.OpenAsync();
        foreach (var (tenant, rows) in new[] { (pair.First, RowsFirst), (pair.Second, RowsSecond) })
        {
            var expected = Expected(rows);
            Assert.Equal(expected, await ReadThroughModelAsync(tenant.TenantId));
            Assert.Equal(expected, await ReadThroughRowLevelSecurityAsync(connection, tenant.TenantId));
        }
    }

    private sealed record HeldApiRows(string PatientId, string InsurancePayerId, string InsuranceId, string OrderId, string OrderTestId, string TestId, string PaymentId, string PerformerId, string SendOutItemId);

    private sealed record HeldFinanceRows(string Label, string EmployeeId, string DepartmentId, DateTime CreatedOn, DateTime ModifiedOn,
        string RegisterId, string RegisterCode, string ShiftId, string ShiftNumber, string PreauthId, string PreauthNumber, string PreauthNote, string PreauthItemId, string PreauthItemName,
        string ReceiptId, string ReceiptFiscalNumber, string InvoiceId, string InvoiceNumber, string InvoiceNote, string LineId, string LineDescription,
        string EvaluationId, int EvaluationYear, string EvaluationNote, string PaymentExportBatchId, string ChargeExportBatchId, string PolicyNumber);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a760000-0000-4000-8000-000000000001", "Лабораторія розрахунків А", "0d760000-0000-4000-8000-000000000001", "м. Київ, вул. Розрахункова, 1", "+380441000101",
        "0e760000-0000-4000-8000-000000000001", "test-user-held-finance-tenant-a", "0f760000-0000-4000-8000-000000000001", "Розрахункова", "Людмила", "Іванівна",
        new DateTime(1984, 8, 6, 0, 0, 0, DateTimeKind.Utc), "F", "3100000101", "+380501000101", "held-finance-a@example.com", "м. Київ", "Бухгалтерка тенанта А",
        new DateTime(2022, 11, 1, 0, 0, 0, DateTimeKind.Utc), "Бухгалтер", "CERT-HT101-A-0001", new Guid("0c760000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a760000-0000-4000-8000-000000000002", "Лабораторія розрахунків Б", "0d760000-0000-4000-8000-000000000002", "м. Львів, вул. Розрахункова, 2", "+380322000102",
        "0e760000-0000-4000-8000-000000000002", "test-user-held-finance-tenant-b", "0f760000-0000-4000-8000-000000000002", "Розрахунковий", "Ярослав", "Богданович",
        new DateTime(1979, 1, 12, 0, 0, 0, DateTimeKind.Utc), "M", "3100000102", "+380501000102", "held-finance-b@example.com", "м. Львів", "Бухгалтер тенанта Б",
        new DateTime(2020, 6, 22, 0, 0, 0, DateTimeKind.Utc), "Бухгалтер", "CERT-HT101-B-0002", new Guid("0c760000-0000-4000-8000-000000000002"));

    private static readonly HeldFinanceRows HeldRowsFirst = new("тенант А", "0e760000-0000-4000-8000-000000000001", "0d760000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b760100-0000-4000-8000-000000000001", "HT101-CR", "0b760200-0000-4000-8000-000000000001", "HT101-SH-0001",
        "0b760300-0000-4000-8000-000000000001", "HT101-PA-0001", "Погоджено страховою частково, тенант А", "0b760400-0000-4000-8000-000000000001", "Глюкоза за полісом, тенант А",
        "0b760500-0000-4000-8000-000000000001", "HT101-FN-A-0001", "0b760600-0000-4000-8000-000000000001", "HT101-INV-0001", "Рахунок звірено, тенант А",
        "0b760700-0000-4000-8000-000000000001", "Глюкоза у зовнішній лабораторії, тенант А",
        "0b760800-0000-4000-8000-000000000001", 2026, "Партнер відповідає вимогам, тенант А", "0b760900-0000-4000-8000-000000000001", "0b760a00-0000-4000-8000-000000000001", "HT101-POL-A-0001");

    private static readonly HeldFinanceRows HeldRowsSecond = new("тенант Б", "0e760000-0000-4000-8000-000000000002", "0d760000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b760100-0000-4000-8000-000000000002", "HT101-CR", "0b760200-0000-4000-8000-000000000002", "HT101-SH-0001",
        "0b760300-0000-4000-8000-000000000002", "HT101-PA-0001", "Погоджено страховою частково, тенант Б", "0b760400-0000-4000-8000-000000000002", "Глюкоза за полісом, тенант Б",
        "0b760500-0000-4000-8000-000000000002", "HT101-FN-B-0002", "0b760600-0000-4000-8000-000000000002", "HT101-INV-0001", "Рахунок звірено, тенант Б",
        "0b760700-0000-4000-8000-000000000002", "Глюкоза у зовнішній лабораторії, тенант Б",
        "0b760800-0000-4000-8000-000000000002", 2025, "Партнер відповідає вимогам, тенант Б", "0b760900-0000-4000-8000-000000000002", "0b760a00-0000-4000-8000-000000000002", "HT101-POL-B-0002");

    private static async Task<JsonNode> HeldJson(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> HeldSharedDictionaryRowAsync(HttpClient c, string dictionary, string code, object body)
    {
        var existing = await c.GetAsync($"/api/v1/lab/dictionaries/{dictionary}/{code}");
        if (existing.IsSuccessStatusCode) return await HeldJson(existing);
        Assert.Equal(404, (int)existing.StatusCode);
        return await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/dictionaries/{dictionary}", body));
    }

    private static async Task<HeldApiRows> HeldApiRowsAsync(HttpClient c, HeldFinanceRows rows)
    {
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/payers", new { code = "PATIENT", name = "Пацієнт, " + rows.Label, kind = "PATIENT", isActive = true }));
        var insurer = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/payers", new { code = "HT101-INS", name = "Страхова програма, " + rows.Label, kind = "INSURANCE", coveragePct = 80.0, isActive = true }));
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT101-BM", new { code = "HT101-BM", name = "Сироватка крові, " + rows.Label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT101-TUBE", new { code = "HT101-TUBE", name = "Пробірка з гелем, " + rows.Label, colorCode = "#B22222", volumeMl = 5.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT101GLU", name = "Глюкоза, " + rows.Label, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 250.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Розрахункова", firstName = "Ольга, " + rows.Label, birthDate = "1986-05-17", gender = "F" }));
        var patientId = patient["id"]!.GetValue<string>();
        var insurance = await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/patients/{patientId}/insurances", new
        {
            payerId = "HT101-INS", policyNumber = rows.PolicyNumber, validFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), validTo = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), note = "Поліс ДМС, " + rows.Label, isActive = true
        }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId, testIds = new[] { "HT101GLU" } }));
        var orderId = order["id"]!.GetValue<string>();
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        var orderTestId = order["tests"]![0]!["id"]!.GetValue<string>();
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var billing = await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/payments", new { amount = 100.0, method = "CASH", note = "Оплата в касі, " + rows.Label }));
        var performer = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/performers", new { code = "HT101-PERF", name = "Зовнішня лабораторія, " + rows.Label, kind = "EXTERNAL", exchangeMode = "MANUAL", isActive = true }));
        var performerId = performer["id"]!.GetValue<string>();
        await HeldJson(await c.PutAsJsonAsync($"/api/v1/lab/performers/{performerId}/tests", new[] { new { testId = "HT101GLU", externalCode = "HT101-EXT-GLU", cost = 150.0, tatHours = 48, isDefaultRoute = false, isActive = true } }));
        await HeldJson(await c.PutAsJsonAsync($"/api/v1/lab/order-tests/{orderTestId}/performer", new { performerId, reason = "Відправка партнеру, " + rows.Label }));
        var sendOut = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/send-out", new { performerId, orderTestIds = new[] { orderTestId }, courierName = "Кур'єр, " + rows.Label, notes = "Реєстр, " + rows.Label }));
        return new HeldApiRows(patientId, insurer["id"]!.GetValue<string>(), insurance["id"]!.GetValue<string>(), orderId, orderTestId, order["tests"]![0]!["testId"]!.GetValue<string>(),
            billing["payments"]![0]!["id"]!.GetValue<string>(), performerId, sendOut["items"]![0]!["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldFinanceRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.CashRegisters.Add(new LabCashRegister
            {
                Id = rows.RegisterId, Code = rows.RegisterCode, Name = "Каса реєстратури, " + rows.Label, FiscalMode = "PRRO", FiscalNumber = "HT101-PRRO-" + rows.PolicyNumber, AdapterCode = "MANUAL",
                DepartmentId = rows.DepartmentId, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.CashShifts.Add(new LabCashShift
            {
                Id = rows.ShiftId, RegisterId = rows.RegisterId, Number = rows.ShiftNumber, Status = "CLOSED", OpenedAt = new DateTime(2026, 11, 19, 8, 0, 0, DateTimeKind.Utc), OpenedById = rows.EmployeeId,
                OpeningCash = 300.00m, ClosedAt = new DateTime(2026, 11, 19, 18, 0, 0, DateTimeKind.Utc), ClosedById = rows.EmployeeId, ClosingCashActual = 400.00m, ZReportNumber = 7,
                ZReportJson = "{\"zReport\":7,\"tenant\":\"" + rows.Label + "\"}", Note = "Зміну закрито, " + rows.Label,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Preauths.Add(new LabPreauth
            {
                Id = rows.PreauthId, Number = rows.PreauthNumber, PayerId = api.InsurancePayerId, PatientId = api.PatientId, PatientInsuranceId = api.InsuranceId, OrderId = api.OrderId, Status = "PARTIAL",
                AuthorizationNumber = "HT101-GL-" + rows.PolicyNumber, RequestedAmount = 250.00m, ApprovedAmount = 200.00m, RequestedAt = new DateTime(2026, 11, 19, 8, 40, 0, DateTimeKind.Utc),
                RequestedById = rows.EmployeeId, DecidedAt = new DateTime(2026, 11, 19, 8, 55, 0, DateTimeKind.Utc), DecidedById = rows.EmployeeId, ValidTo = new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc),
                RejectReason = "Частина послуг поза програмою, " + rows.Label, Note = rows.PreauthNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PreauthItems.Add(new LabPreauthItem
            {
                Id = rows.PreauthItemId, PreauthId = rows.PreauthId, TestId = api.TestId, Code = "HT101GLU", Name = rows.PreauthItemName, Amount = 200.00m, IsApproved = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.FiscalReceipts.Add(new LabFiscalReceipt
            {
                Id = rows.ReceiptId, PaymentId = api.PaymentId, RegisterId = rows.RegisterId, ShiftId = rows.ShiftId, Kind = "SALE", Amount = 100.00m, Method = "CASH", Status = "FISCALIZED",
                FiscalNumber = rows.ReceiptFiscalNumber, FiscalAt = new DateTime(2026, 11, 19, 9, 1, 0, DateTimeKind.Utc), AdapterCode = "MANUAL", ErrorText = "Немає помилок, " + rows.Label,
                RequestJson = "{\"amount\":100.00,\"tenant\":\"" + rows.Label + "\"}",
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PerformerInvoices.Add(new LabPerformerInvoice
            {
                Id = rows.InvoiceId, PerformerId = api.PerformerId, Number = rows.InvoiceNumber, InvoiceDate = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc),
                PeriodFrom = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), PeriodTo = new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc), Amount = 150.00m, Status = "PAID",
                ExpectedAmount = 150.00m, Difference = 0.00m, ReconciledAt = new DateTime(2026, 11, 19, 13, 0, 0, DateTimeKind.Utc), ReconciledById = rows.EmployeeId,
                ResolveReason = "Суми збігаються, " + rows.Label, PaidAmount = 150.00m, PaidAt = new DateTime(2026, 11, 19, 14, 0, 0, DateTimeKind.Utc), PaymentRef = "HT101-PAY-" + rows.PolicyNumber,
                Note = rows.InvoiceNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PerformerInvoiceLines.Add(new LabPerformerInvoiceLine
            {
                Id = rows.LineId, InvoiceId = rows.InvoiceId, SendOutItemId = api.SendOutItemId, ExternalOrderNumber = "HT101-EXT-ORD-" + rows.PolicyNumber, ExternalCode = "HT101-EXT-GLU",
                Description = rows.LineDescription, Amount = 150.00m, ExpectedAmount = 150.00m, MatchStatus = "MATCHED",
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PerformerEvaluations.Add(new LabPerformerEvaluation
            {
                Id = rows.EvaluationId, PerformerId = api.PerformerId, Year = rows.EvaluationYear, TatScore = 4, QualityScore = 5, ServiceScore = 4, PriceScore = 3, TotalScore = 4.00m, Decision = "APPROVED",
                MetricsJson = "{\"tatHours\":46,\"tenant\":\"" + rows.Label + "\"}", EvaluatedById = rows.EmployeeId, EvaluatedAt = new DateTime(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc),
                NextReviewAt = new DateTime(2027, 11, 19, 0, 0, 0, DateTimeKind.Utc), Note = rows.EvaluationNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var payment = await db.Payments.FirstAsync(x => x.Id == api.PaymentId);
            payment.ShiftId = rows.ShiftId; payment.RegisterId = rows.RegisterId; payment.ExportBatchId = rows.PaymentExportBatchId;
            var charges = await db.OrderCharges.Where(x => x.OrderId == api.OrderId).ToListAsync();
            Assert.Single(charges);
            charges[0].ExportBatchId = rows.ChargeExportBatchId;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldFinanceRows rows) => Lines(
        ("lab_preauth", new[] { rows.PreauthNote }),
        ("lab_preauth_item", new[] { rows.PreauthItemName }),
        ("lab_fiscal_receipt", new[] { rows.ReceiptFiscalNumber }),
        ("lab_performer_invoice", new[] { rows.InvoiceNote }),
        ("lab_performer_invoice_line", new[] { rows.LineDescription }),
        ("lab_performer_evaluation", new[] { rows.EvaluationNote }),
        ("lab_payment", new[] { rows.ShiftId + " / " + rows.RegisterId + " / " + rows.PaymentExportBatchId }),
        ("lab_order_charge", new[] { rows.ChargeExportBatchId }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_preauth", await db.Preauths.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_preauth_item", await db.PreauthItems.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_fiscal_receipt", await db.FiscalReceipts.AsNoTracking().Select(x => x.FiscalNumber!).ToListAsync()),
            ("lab_performer_invoice", await db.PerformerInvoices.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_performer_invoice_line", await db.PerformerInvoiceLines.AsNoTracking().Select(x => x.Description!).ToListAsync()),
            ("lab_performer_evaluation", await db.PerformerEvaluations.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_payment", await db.Payments.AsNoTracking().Select(x => x.ShiftId! + " / " + x.RegisterId! + " / " + x.ExportBatchId!).ToListAsync()),
            ("lab_order_charge", await db.OrderCharges.AsNoTracking().Select(x => x.ExportBatchId!).ToListAsync())));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_preauth", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_preauth")),
        ("lab_preauth_item", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_preauth_item")),
        ("lab_fiscal_receipt", await InTenantAsync(connection, tenantId, "SELECT fiscal_number FROM lab_fiscal_receipt")),
        ("lab_performer_invoice", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_performer_invoice")),
        ("lab_performer_invoice_line", await InTenantAsync(connection, tenantId, "SELECT description FROM lab_performer_invoice_line")),
        ("lab_performer_evaluation", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_performer_evaluation")),
        ("lab_payment", await InTenantAsync(connection, tenantId, "SELECT shift_id || ' / ' || register_id || ' / ' || export_batch_id FROM lab_payment")),
        ("lab_order_charge", await InTenantAsync(connection, tenantId, "SELECT export_batch_id FROM lab_order_charge")));

    [Fact]
    public async Task Preauth_fiscal_performer_settlement_and_payment_columns_written_in_one_tenant_are_not_visible_in_the_other()
    {
        var pair = await _f.CreateTenantPairAsync(HeldTenantFirst, HeldTenantSecond);
        var apiFirst = await HeldApiRowsAsync(pair.FirstClient, HeldRowsFirst);
        var apiSecond = await HeldApiRowsAsync(pair.SecondClient, HeldRowsSecond);
        await WriteHeldRowsAsync(pair.First.TenantId, apiFirst, HeldRowsFirst);
        await WriteHeldRowsAsync(pair.Second.TenantId, apiSecond, HeldRowsSecond);

        await using var connection = new NpgsqlConnection(_f.AppConnectionString);
        await connection.OpenAsync();
        foreach (var (tenant, rows) in new[] { (pair.First, HeldRowsFirst), (pair.Second, HeldRowsSecond) })
        {
            var expected = HeldExpected(rows);
            Assert.Equal(expected, await HeldReadThroughModelAsync(tenant.TenantId));
            Assert.Equal(expected, await HeldReadThroughRowLevelSecurityAsync(connection, tenant.TenantId));
        }
    }
}

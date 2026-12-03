using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Mis;
using MedLink.LIS.Core.Barcodes;
using Core.Security;
using CoreRecordState = Core.Base.Data.RecordState;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed partial class SeedService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private readonly LisDbContext _db;
    private readonly ILogger<SeedService> _logger;
    private bool _demoTenant;

    public SeedService(LisDbContext db, ILogger<SeedService> logger) { _db = db; _logger = logger; }

    public bool DemoTenant => _demoTenant;

    public string SeedId(string key) => _demoTenant ? DeterministicGuid.For(key) : DeterministicGuid.For(_db.CurrentTenantId + ":" + key);

    public static string MarkerCode(string pack) => DeterministicGuid.For("seed-marker:" + pack);

    public static T ReadResource<T>(string name)
    {
        var asm = typeof(SeedService).Assembly;
        var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))
                      ?? throw new FileNotFoundException($"Вбудований ресурс сіду {name} не знайдено");
        using var s = asm.GetManifestResourceStream(resName)!;
        return JsonSerializer.Deserialize<T>(s, Json)!;
    }

    public static JsonElement ReadCoreAnalyzerTypes()
    {
        var asm = typeof(MedLink.LIS.Core.Contracts.ConnectorConfigDto).Assembly;
        var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("analyzer_types.json", StringComparison.OrdinalIgnoreCase))
                      ?? throw new FileNotFoundException("Ресурс analyzer_types.json у MedLink.LIS.Core не знайдено");
        using var s = asm.GetManifestResourceStream(resName)!;
        return JsonSerializer.Deserialize<JsonElement>(s, Json);
    }

    public async Task SeedAsync()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var created = await SeedTenantAsync();
        _demoTenant = created || await HasSeedEmployeesAsync();
        await SeedSettingsAsync();
        RightsSeedHelper.RenameFormerCaptions(_db);
        await _db.SaveChangesAsync();
        await SeedOrgAsync();
        await SeedEhealthCatalogAsync();
        await EnsureMisDefaultBaseUrlAsync();
        await SeedSecurityAsync();
        await SeedPermissionsAsync();
        await SeedDictionariesAsync();
        await SeedSectionsAsync();
        await SeedTestsAndProfilesAsync();
        await SeedReferenceLayersAsync();
        await SeedReflexRulesAsync();
        await SeedMicrobiologyAsync();
        if (_demoTenant) await SeedAnalyzersAsync();
        await SeedPerformersAsync();
        await SeedBillingAsync();
        if (_demoTenant) await SeedQcMaterialsAsync();
        await SeedCountersAsync();
        await SeedContainerTypesAsync();
        await SeedPathologyAsync();
        await SeedReferenceDirectoriesAsync();
        await SeedFirstStartFillsAsync();
        await EnsureGlobalAdminAsync();
        _logger.LogInformation("Сід довідників тенанта {Tenant} завершено за {Ms} мс", _db.CurrentTenantId, sw.ElapsedMilliseconds);
    }

    /// <summary>
    /// The identity global administrator can enter the laboratory without a MIS organization.
    /// The employee is still stored on the laboratory tenant so the rest of the API has a tenant.
    /// </summary>
    private async Task EnsureGlobalAdminAsync()
    {
        const string role = "LAB_ADMIN";
        await _db.Database.ExecuteSqlRawAsync(
            "SELECT set_config({0}, {1}, true)",
            DbContextExtensions.UserSetting,
            DemoDataSeeder.GlobalAdminIdentityUserId);
        var person = await _db.Persons.FirstOrDefaultAsync(p => p.UserId == DemoDataSeeder.GlobalAdminIdentityUserId);
        if (person == null)
        {
            person = new CmnPerson
            {
                Id = DemoDataSeeder.GlobalAdminPerson,
                LastName = "Адміністратор",
                Name = "Глобальний",
                NoIpn = true,
                UserId = DemoDataSeeder.GlobalAdminIdentityUserId
            };
            person.Caption = CmnPerson.BuildCaption(person.LastName, person.Name, null);
            _db.Persons.Add(person);
        }

        var tenantId = _db.CurrentTenantId;
        if (await _db.Employees.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(e => (e.Id == DemoDataSeeder.GlobalAdminEmployee || e.PersonId == person.Id) && e.TenantId != tenantId))
            return;

        var employee = await _db.Employees.Include(e => e.LabSettings).Include(e => e.Membership)
            .FirstOrDefaultAsync(e => e.Id == DemoDataSeeder.GlobalAdminEmployee || e.PersonId == person.Id);
        if (employee == null)
        {
            var departmentId = await _db.Divisions.OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync();
            var roleId = await SeedEmployeeSecurityAsync(DemoDataSeeder.GlobalAdminEmployee, role);
            employee = new OrgEmployee
            {
                Id = DemoDataSeeder.GlobalAdminEmployee,
                Person = person,
                PersonId = person.Id,
                Caption = person.Caption,
                TenantId = _db.CurrentTenantId,
                Membership = new IdMembership
                {
                    Id = DemoDataSeeder.GlobalAdminEmployee,
                    TenantId = _db.CurrentTenantId,
                    UserId = person.Id,
                    RoleIds = new List<Guid> { roleId }
                },
                DepartmentId = departmentId,
                PositionTypeIds = new List<string> { await _db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(role)) },
                WorkingStartDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LabSettings = new LabEmployeeSettings
                {
                    EmployeeId = DemoDataSeeder.GlobalAdminEmployee,
                    TenantId = _db.CurrentTenantId,
                    LabRoles = new List<string> { role },
                    PositionName = "Глобальний адміністратор",
                    IsActive = true
                }
            };
            _db.Employees.Add(employee);
            await _db.SaveChangesAsync();
            return;
        }

        if (string.IsNullOrEmpty(person.UserId)) person.UserId = DemoDataSeeder.GlobalAdminIdentityUserId;
        if (employee.LabSettings == null)
        {
            employee.LabSettings = new LabEmployeeSettings
            {
                EmployeeId = employee.Id,
                TenantId = employee.TenantId,
                LabRoles = new List<string> { role },
                PositionName = "Глобальний адміністратор",
                IsActive = true
            };
        }
        await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, employee.Id, new[] { role });
        await _db.SaveChangesAsync();
    }

    private async Task<bool> SeedTenantAsync()
    {
        var created = false;
        if (!await _db.Tenants.AnyAsync())
        {
            _db.Tenants.Add(new TnTenant { Id = _db.CurrentTenantId, Name = "ТОВ «МедЛінк» — Клініко-діагностична лабораторія", Type = TenantTypes.Laboratory });
            created = true;
        }
        if (!await _db.TenantSettings.AnyAsync())
            _db.TenantSettings.Add(new TnSettings());
        await _db.SaveChangesAsync();
        return created;
    }

    private async Task<bool> HasSeedEmployeesAsync()
    {
        var ids = ReadResource<JsonElement>("org.json").GetProperty("employees").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToList();
        return await _db.Employees.AnyAsync(e => ids.Contains(e.Id));
    }

    private async Task SeedSettingsAsync()
    {
        if (await _db.Settings.AnyAsync()) return;
        var s = ReadResource<JsonElement>("settings.json");
        var settings = JsonSerializer.Deserialize<LabSettings>(s.GetRawText(), Json) ?? new LabSettings();
        settings.Id = SeedId("lab-settings-default");
        if (s.TryGetProperty("reportTemplates", out var rt)) settings.ReportTemplates = JsonSerializer.Deserialize<Dictionary<string, bool>>(rt.GetRawText(), Json) ?? new();
        _db.Settings.Add(settings);
        if (!await _db.Requisites.AnyAsync())
            _db.Requisites.Add(new TnRequisites { LegalName = settings.Name, Edrpou = settings.Edrpou, Address = settings.Address, Phone = settings.Phone, Email = settings.Email, LicenseNumber = settings.LicenseNumber, LogoUrl = settings.LogoBase64 });
        await _db.SaveChangesAsync();
    }

    private async Task SeedOrgAsync()
    {
        var org = ReadResource<JsonElement>("org.json");
        if (!await _db.EnumRecords.AnyAsync())
        {
            void E(string type, string code, string caption) => _db.EnumRecords.Add(new CmnEnumRecord { EnumType = type, Code = code, Caption = caption });
            void G(string id, string code, string caption) => _db.EnumRecords.Add(new CmnEnumRecord { Id = id, EnumType = "Gender", Code = code, Caption = caption });
            G("01f0eff5-a698-4873-a45b-ad034a386d08", "F", "Жінка");
            G("24246b86-5324-4031-801a-4a3ce452baca", "O", "Інший");
            G("da5c673d-fe44-4ea6-93d6-f9c0a5695b08", "N", "Не застосовується");
            G("e7c650cc-db1b-4c9f-8b83-06d36e1139c9", "A", "Невизначений");
            G("4a27f64a-f484-4b8d-a0bd-17c242e2440e", "U", "Невідомий");
            G("07b60329-7282-4262-9409-b24ea4440428", "M", "Чоловік");
            E("DepartmentType", "02", "Діагностичне");
            E("DepartmentType", "03", "Лікувальне");
            E("DepartmentType", "05", "Філія");
            E("DepartmentType", "06", "Підрозділ");
            E("OrgPositionType", "0001", "Інші");
            E("OrgPositionType", "0002", "Лікарі");
            E("OrgPositionType", "0003", "Лаборанти");
            E("OrgPositionType", "0005", "Середній мед.персонал");
            E("PrivacyRequestType", "Uknown", "Не опитували");
            E("MedicalDocumentType", "AmbCard", "Амбулаторна карта");
            E("MedicalDocumentType", "DiagnosticReport", "DiagnosticReport");
            E("PatientCardType", "person", "Особа");
            E("MedicalReferralStatus", "active", "Активне");
            E("MedicalReferralStatus", "completed", "Погашене");
            E("MedicalReferralStatus", "recalled", "Відкликане");
            E("MedicalReferralProcessingStatusInEhealth", "new", "Нове");
            E("MedicalReferralProcessingStatusInEhealth", "in_progress", "Взято в роботу");
            E("MedicalReferralProcessingStatusInEhealth", "completed", "Виконано");
            await _db.SaveChangesAsync();
        }
        if (_demoTenant)
        {
            var divisionCodes = (await _db.Divisions.Select(d => d.Code).ToListAsync()).ToHashSet();
            foreach (var el in org.GetProperty("departments").EnumerateArray())
            {
                var code = Str(el, "code")!;
                if (divisionCodes.Contains(code)) continue;
                var kind = el.GetProperty("departmentType").GetString()!;
                _db.Divisions.Add(new TnDivision
                {
                    Id = Str(el, "id") ?? SeedId("division:" + code), Code = code, Name = Str(el, "name")!, Address = Str(el, "address"),
                    Type = kind, Phone = Str(el, "phone"), DepartmentTypeId = await _db.EnumRecordIdAsync("DepartmentType", OrgDictionaryService.DepartmentTypeCodeFor(kind))
                });
                divisionCodes.Add(code);
            }
            await _db.SaveChangesAsync();
            foreach (var el in org.GetProperty("employees").EnumerateArray())
            {
                var id = el.GetProperty("id").GetString()!;
                if (await _db.Employees.AnyAsync(x => x.Id == id)) continue;
                var personId = DeterministicGuid.For("person:employee:" + id);
                var person = await _db.Persons.FirstOrDefaultAsync(p => p.Id == personId);
                if (person == null)
                {
                    var parts = Str(el, "fullName")!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    person = new CmnPerson
                    {
                        Id = personId, LastName = parts.ElementAtOrDefault(0), Name = parts.ElementAtOrDefault(1), MiddleName = parts.ElementAtOrDefault(2),
                        Phone = Str(el, "phone"), Email = Str(el, "email"), NoIpn = true
                    };
                    person.Caption = CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName);
                }
                var role = el.GetProperty("labRole").GetString()!;
                var departmentCode = Str(el, "departmentCode") ?? throw new InvalidOperationException($"Співробітник {id}: departmentCode не задано");
                var departmentId = await _db.Divisions.Where(d => d.Code == departmentCode).Select(d => d.Id).SingleOrDefaultAsync()
                    ?? throw new InvalidOperationException($"Співробітник {id}: підрозділ з кодом {departmentCode} не знайдено");
                var roleId = await SeedEmployeeSecurityAsync(id, role);
                var e = new OrgEmployee
                {
                    Id = id, Person = person, PersonId = person.Id, Caption = person.Caption, TenantId = _db.CurrentTenantId,
                    Membership = new IdMembership { Id = id, TenantId = _db.CurrentTenantId, UserId = person.Id, RoleIds = new List<Guid> { roleId } },
                    DepartmentId = departmentId, PositionTypeIds = new List<string> { await _db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(role)) }, WorkingStartDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                };
                e.LabSettings = new LabEmployeeSettings { EmployeeId = id, LabRoles = new List<string> { role }, PositionName = Str(el, "positionName"), DigitalSignatureCertId = Str(el, "digitalSignatureCertId") };
                _db.Employees.Add(e);
            }
            var patientIds = (await _db.Patients.Select(p => p.Id).ToListAsync()).ToHashSet();
            foreach (var el in org.GetProperty("patients").EnumerateArray())
            {
                var id = el.GetProperty("id").GetString()!;
                if (patientIds.Contains(id)) continue;
                var req = JsonSerializer.Deserialize<NewPatientRequest>(el.GetRawText(), Json)!;
                if (req.BirthDate.HasValue) req.BirthDate = DateTime.SpecifyKind(req.BirthDate.Value, DateTimeKind.Utc);
                var card = MedLinkPeople.NewPatient(req, _db.CurrentTenantId);
                card.Id = id;
                _db.Patients.Add(card);
            }
        }

        if (!await _db.ReferralCategories.AnyAsync(c => c.Code == MedLinkDefaults.ReferralCategoryLaboratoryCode))
        {
            _db.ReferralCategories.Add(new EheMedicalReferralCategory { Code = MedLinkDefaults.ReferralCategoryLaboratoryCode, Name = MedLinkDefaults.ReferralCategoryLaboratoryCode, EhealthCode = MedLinkDefaults.ReferralCategoryLaboratoryCode, IsUsedInEhealth = true });
            await _db.SaveChangesAsync();
        }
        var laboratoryCategoryId = await _db.ReferralCategoryIdAsync(MedLinkDefaults.ReferralCategoryLaboratoryCode);
        var catalogCodes = (await _db.ServiceCatalog.Where(s => s.Code != null).Select(s => s.Code!).ToListAsync()).ToHashSet();
        var organizationServiceIds = (await _db.OrganizationServices.Select(s => s.Id).ToListAsync()).ToHashSet();
        foreach (var el in org.GetProperty("services").EnumerateArray())
        {
            var code = Str(el, "code")!;
            if (catalogCodes.Add(code))
                _db.ServiceCatalog.Add(new EheServiceCatalogService
                {
                    Id = DeterministicGuid.For("ehealth-service:" + code), Code = code, Name = Str(el, "name"), Caption = Str(el, "name"),
                    MedicalReferralCategoryId = laboratoryCategoryId
                });
            var serviceId = el.GetProperty("id").GetString()!;
            if (_demoTenant && organizationServiceIds.Add(serviceId))
                _db.OrganizationServices.Add(new OrgOrganizationService
                {
                    Id = serviceId, Caption = Str(el, "name"), Price = el.GetProperty("price").GetDecimal(), TenantId = _db.CurrentTenantId, Duration = 15
                });
        }
        if (!catalogCodes.Contains(MedLinkDefaults.GenericLabServiceCode))
            _db.ServiceCatalog.Add(new EheServiceCatalogService
            {
                Code = MedLinkDefaults.GenericLabServiceCode, Name = "Лабораторне дослідження (загальна послуга)", Caption = "Лабораторне дослідження (загальна послуга)",
                MedicalReferralCategoryId = laboratoryCategoryId
            });
        await _db.SaveChangesAsync();
        if (!_demoTenant) return;
        var catalog = await _db.ServiceCatalog.AsNoTracking().Where(s => s.Code != null).ToDictionaryAsync(s => s.Code!, s => s.Id);
        var statusActiveId = await _db.EnumRecordIdAsync("MedicalReferralStatus", "active");
        var processingNewId = await _db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "new");
        var referralIds = (await _db.Referrals.Select(r => r.Id).ToListAsync()).ToHashSet();
        foreach (var el in org.GetProperty("referrals").EnumerateArray())
        {
            var id = el.GetProperty("id").GetString()!;
            if (referralIds.Contains(id)) continue;
            var patientId = Str(el, "patientId");
            var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId);
            _db.Referrals.Add(new EheIncomingMedicalReferral
            {
                Id = id, RefNumber = Str(el, "referralCode"), Caption = Str(el, "serviceName"), TenantId = _db.CurrentTenantId,
                PatientCardId = patientId, PatientShortName = patient?.Caption, ServiceCatalogServiceId = catalog[Str(el, "serviceCode")!],
                MedicalReferralCategoryId = laboratoryCategoryId, StatusId = statusActiveId, PriorityId = MedLinkEnums.EmptyGuid,
                ProcessingStatusInEhealthId = processingNewId,
                ExpirationDate = DateTime.UtcNow.Date.AddDays(30)
            });
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedPerformersAsync()
    {
        var existing = (await _db.Performers.Select(p => p.Code).ToListAsync()).ToHashSet();
        // Демо-дані можуть перейменувати засіяного виконавця (ХОКЛ: SYNEVO → DIALAB) — тоді код уже інший, а ідентифікатор той самий.
        var existingIds = (await _db.Performers.Select(p => p.Id).ToListAsync()).ToHashSet();
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        foreach (var el in ReadResource<List<JsonElement>>("performers.json"))
        {
            var p = JsonSerializer.Deserialize<LabPerformer>(el.GetRawText(), Json)!;
            if (!existing.Add(p.Code)) continue;
            p.Id = _demoTenant && Str(el, "id") is { } jsonId ? jsonId : SeedId("performer:" + p.Code);
            if (existingIds.Contains(p.Id)) continue;
            p.Tests = new();
            foreach (var t in el.GetProperty("tests").EnumerateArray())
            {
                var code = t.GetProperty("testCode").GetString()!;
                if (!tests.TryGetValue(code, out var testId)) continue;
                var pt = JsonSerializer.Deserialize<LabPerformerTest>(t.GetRawText(), Json)!;
                pt.Id = SeedId($"performer-test:{p.Code}:{code}");
                pt.PerformerId = p.Id; pt.TestId = testId;
                p.Tests.Add(pt);
            }
            _db.Performers.Add(p);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedBillingAsync()
    {
        var b = ReadResource<JsonElement>("billing.json");
        var profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        (string? P, string? T) Ref(string code) => profiles.TryGetValue(code, out var p) ? (p, null) : tests.TryGetValue(code, out var t) ? (null, t) : throw new InvalidOperationException($"billing.json: невідомий код {code}");
        DateTime? D(JsonElement el, string n) => el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? DateTime.SpecifyKind(DateTime.Parse(v.GetString()!), DateTimeKind.Utc) : null;
        var lists = await _db.PriceLists.AsNoTracking().ToDictionaryAsync(l => l.Code, l => l.Id);
        foreach (var el in b.GetProperty("priceLists").EnumerateArray())
        {
            var code = el.GetProperty("code").GetString()!;
            if (lists.ContainsKey(code)) continue;
            var l = new LabPriceList { Id = SeedId("pricelist:" + code), Code = code, Name = el.GetProperty("name").GetString()!, ValidFrom = D(el, "validFrom"), ValidTo = D(el, "validTo"),
                IsDefault = el.TryGetProperty("isDefault", out var d) && d.GetBoolean() };
            foreach (var it in el.GetProperty("items").EnumerateObject()) { var (pid, tid) = Ref(it.Name); l.Items.Add(new LabPriceListItem { Id = SeedId($"pricelist-item:{code}:{it.Name}"), PriceListId = l.Id, ProfileId = pid, TestId = tid, Price = it.Value.GetDecimal() }); }
            if (el.TryGetProperty("packages", out var pk))
                foreach (var pe in pk.EnumerateArray())
                    l.Packages.Add(new LabPricePackage { Id = SeedId($"pricelist-package:{code}:{pe.GetProperty("code").GetString()}"), PriceListId = l.Id, Code = pe.GetProperty("code").GetString()!, Name = pe.GetProperty("name").GetString()!, Price = pe.GetProperty("price").GetDecimal(),
                        MemberIds = pe.GetProperty("members").EnumerateArray().Select(m => { var (pid, tid) = Ref(m.GetString()!); return pid ?? tid!; }).ToList() });
            _db.PriceLists.Add(l);
            await _db.SaveChangesAsync();
            lists[code] = l.Id;
        }
        var payers = await _db.Payers.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
        foreach (var el in b.GetProperty("payers").EnumerateArray())
        {
            var p = JsonSerializer.Deserialize<LabPayer>(el.GetRawText(), Json)!;
            if (payers.ContainsKey(p.Code)) continue;
            p.Id = SeedId("payer:" + p.Code);
            p.ContractValidTo = D(el, "contractValidTo");
            if (el.TryGetProperty("priceListCode", out var pl)) p.PriceListId = lists[pl.GetString()!];
            _db.Payers.Add(p);
            payers[p.Code] = p.Id;
        }
        await _db.SaveChangesAsync();
        if (!_demoTenant) return;
        var policies = (await _db.PatientInsurances.Select(x => x.PolicyNumber).ToListAsync()).ToHashSet();
        foreach (var el in b.GetProperty("policies").EnumerateArray())
        {
            var number = el.GetProperty("policyNumber").GetString()!;
            var patientId = el.GetProperty("patientId").GetString()!;
            if (policies.Contains(number) || !await _db.Patients.AnyAsync(x => x.Id == patientId)) continue;
            _db.PatientInsurances.Add(new OrdPatientInsurance
            {
                PatientCardId = patientId, PayerId = payers[el.GetProperty("payerCode").GetString()!],
                PolicyNumber = number, ValidFrom = D(el, "validFrom"), ValidTo = D(el, "validTo")
            });
        }
        var program = b.GetProperty("nszuProgramId").GetString();
        var referralId = ReadResource<JsonElement>("org.json").GetProperty("referrals")[0].GetProperty("id").GetString();
        var r1 = await _db.Referrals.FirstOrDefaultAsync(r => r.Id == referralId);
        if (r1 != null && string.IsNullOrEmpty(r1.MedicalServiceProgramId)) r1.MedicalServiceProgramId = program;
        await _db.SaveChangesAsync();
    }

    private async Task SeedPermissionsAsync()
    {
        var existing = await _db.Permissions.AsNoTracking().Select(p => p.Code).ToListAsync();
        foreach (var p in Helpers.PermissionCatalog.Permissions().Where(p => !existing.Contains(p.Code)))
            _db.Permissions.Add(new IdPermission { Code = p.Code, Caption = p.Caption });
        await _db.SaveChangesAsync();
    }

    private async Task SeedSecurityAsync()
    {
        var sec = RightsSeedHelper.Security;
        var existingOperationRights = await _db.OperationRights!.AsNoTracking().ToListAsync();
        foreach (var right in RightsSeedHelper.CreateOperationRights())
        {
            if (!existingOperationRights.Any(x => x.OperationName == right.OperationName && x.AccessLevel == right.AccessLevel))
                _db.OperationRights!.Add(right);
        }
        await _db.SaveChangesAsync();

        var operationRights = await _db.OperationRights!.AsNoTracking().ToListAsync();
        foreach (var labRole in sec.LabRoles)
        {
            var profile = RightsSeedHelper.CreateProfileIfAbsent(_db, labRole.Caption);
            var role = RightsSeedHelper.CreateRoleIfAbsent(_db, labRole.Caption);
            RightsSeedHelper.CreateProfileRoleIfAbsent(_db, profile, role);
            var roleRights = sec.OperationsOf(labRole.Code)
                .Select(op => operationRights.First(x => x.OperationName == op && x.AccessLevel == AccessLevel.Write)).ToList();
            RightsSeedHelper.RemoveRoleOperationRightsNotIn(_db, role.Id, sec.OperationsOf(labRole.Code));
            RightsSeedHelper.CreateUpdateRoleOperationRightsIfDiffer(_db, role.Id, roleRights);
        }
        await _db.SaveChangesAsync();

        await new MisRoleCatalog(_db, Microsoft.Extensions.Logging.Abstractions.NullLogger<MisRoleCatalog>.Instance)
            .EnsureProfileTypesAsync(sec.LabRoles.Select(r => r.Code));

        foreach (var userProfile in sec.UserProfiles)
        {
            var employee = await _db.Employees.Include(e => e.LabSettings).FirstOrDefaultAsync(e => e.Id == userProfile.EmployeeId);
            if (employee?.LabSettings == null) continue;
            await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, employee.Id, employee.LabSettings.LabRoles);
        }
        var retiredCaptions = sec.LabRoles.SelectMany(r => r.FormerCaptions).Distinct().Where(c => sec.RenamedCaption(c) == null).ToList();
        var retiredProfileIds = await _db.SecurityProfiles!.AsNoTracking().Where(p => retiredCaptions.Contains(p.Caption)).Select(p => p.Id).ToListAsync();
        var retiredUserIds = await _db.UserProfiles!.AsNoTracking().Where(u => retiredProfileIds.Contains(u.ProfileId)).Select(u => u.UserId.ToString()).Distinct().ToListAsync();
        if (retiredUserIds.Count > 0)
        {
            await _db.Database.ExecuteSqlRawAsync("SELECT set_config({0}, '', true)", DbContextExtensions.UserSetting);
            foreach (var employee in await _db.Employees.Include(e => e.LabSettings).Include(e => e.Membership).Where(e => retiredUserIds.Contains(e.Id)).ToListAsync())
            {
                if (employee.LabSettings == null) continue;
                await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, employee.Id, employee.LabSettings.LabRoles);
                if (employee.Membership != null) employee.Membership.RoleIds = await RightsSeedHelper.RoleIdsAsync(_db, employee.LabSettings.LabRoles);
            }
        }
        foreach (var identityUser in sec.IdentityUsers)
        {
            var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == identityUser.EmployeeId);
            var person = employee == null ? null : await _db.Persons.FirstOrDefaultAsync(p => p.Id == employee.PersonId);
            if (person != null && string.IsNullOrEmpty(person.UserId)) person.UserId = identityUser.UserId;
        }
        await _db.SaveChangesAsync();
    }

    private static string? Str(JsonElement el, string name) => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<Guid> SeedEmployeeSecurityAsync(string employeeId, string labRole)
    {
        var sec = RightsSeedHelper.Security;
        var labRoleSeed = sec.ForRole(labRole);
        if (labRoleSeed != null)
        {
            var profile = RightsSeedHelper.CreateProfileIfAbsent(_db, labRoleSeed.Caption);
            var role = RightsSeedHelper.CreateRoleIfAbsent(_db, labRoleSeed.Caption);
            RightsSeedHelper.CreateProfileRoleIfAbsent(_db, profile, role);
            await _db.SaveChangesAsync();
            await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, employeeId, new[] { labRole });
            await _db.SaveChangesAsync();
        }
        var userId = Guid.Parse(employeeId);
        var roleIds = await _db.UserProfiles!.AsNoTracking().Where(u => u.UserId == userId && u.RecordState == CoreRecordState.Active)
            .Join(_db.ProfileRoles!.AsNoTracking().Where(pr => pr.RecordState == CoreRecordState.Active), u => u.ProfileId, pr => pr.ProfileId, (u, pr) => pr.RoleId).Distinct().ToListAsync();
        return roleIds.Count == 1 ? roleIds[0]
            : throw new InvalidOperationException($"Співробітник {employeeId}: sys_user_profile → sys_profile_role дає {roleIds.Count} ролей, очікувалась одна");
    }

    private static int FreeId(HashSet<int> used, int wanted)
    {
        var id = wanted > 0 && !used.Contains(wanted) ? wanted : (used.Count == 0 ? 1 : used.Max() + 1);
        used.Add(id);
        return id;
    }

    private async Task AddSharedAsync<T>(DbSet<T> set, IEnumerable<T> rows, Func<T, string> code) where T : IntEntity
    {
        var existing = await set.ToListAsync();
        var codes = existing.Select(code).ToHashSet();
        var used = existing.Select(x => x.Id).ToHashSet();
        foreach (var row in rows)
        {
            if (!codes.Add(code(row))) continue;
            row.Id = FreeId(used, row.Id);
            set.Add(row);
        }
    }

    private async Task SeedDictionariesAsync()
    {
        await AddSharedAsync(_db.BiomaterialTypes, ReadResource<List<LabBiomaterialType>>("biomaterials.json"), x => x.Code);
        await AddSharedAsync(_db.TubeTypes, ReadResource<List<LabTubeType>>("tube_types.json"), x => x.Code);
        await AddSharedAsync(_db.MethodTypes, ReadResource<List<LabMethodType>>("method_types.json"), x => x.Code);
        // Каталог типів приладів (FR-DIC-005, 69 позицій системи-джерела): порожня БД — увесь каталог; наявна — лише відсутні за кодом
        // (нові типи каталогу з'являються після оновлення; змінені адміністратором позиції не перезаписуються).
        var catalog = ReadCoreAnalyzerTypes().EnumerateArray().Select(el => JsonSerializer.Deserialize<LabAnalyzerType>(el.GetRawText(), Json)!).ToList();
        foreach (var t in catalog) t.Manufacturer ??= GuessManufacturer(t.Name);
        await AddSharedAsync(_db.AnalyzerTypes, catalog, x => x.Code);
        // Нові побудовники замовлень каталогу: тип без завантаження замовлень (NONE) отримує шаблон, якщо каталог його тепер має.
        var withTemplates = catalog.Where(t => !string.Equals(t.OrderTemplate, "NONE", StringComparison.OrdinalIgnoreCase)).ToDictionary(t => t.Code, t => t);
        foreach (var t in await _db.AnalyzerTypes.Where(t => t.OrderTemplate == "NONE").ToListAsync())
            if (withTemplates.TryGetValue(t.Code, out var c)) t.OrderTemplate = c.OrderTemplate;
        await _db.SaveChangesAsync();
    }

    private static string? GuessManufacturer(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("sysmex")) return "Sysmex";
        if (n.Contains("cobas") || n.Contains("сobas") || n.Contains("integra") || n.Contains("urisys") || n.Contains("reflotron")) return "Roche";
        if (n.Contains("mindray")) return "Mindray";
        if (n.Contains("vitros")) return "Ortho Clinical Diagnostics";
        if (n.Contains("radiometer") || n.Contains("abl") || n.Contains("aqt")) return "Radiometer";
        if (n.Contains("huma")) return "Human";
        if (n.Contains("beckman") || n.Contains("access")) return "Beckman Coulter";
        if (n.Contains("siemens") || n.Contains("rapid")) return "Siemens";
        if (n.Contains("maglumi")) return "Snibe";
        if (n.Contains("stago")) return "Stago";
        if (n.Contains("biosystem") || n.Contains("ba200")) return "BioSystems";
        if (n.Contains("pentra")) return "Horiba";
        if (n.Contains("nihon") || n.Contains("mek")) return "Nihon Kohden";
        if (n.Contains("iris")) return "Beckman Coulter";
        if (n.Contains("fuji")) return "Fujifilm";
        if (n.Contains("phadia")) return "Thermo Fisher";
        if (n.Contains("ichroma")) return "Boditech";
        if (n.Contains("erba")) return "Erba Mannheim";
        return null;
    }

    private async Task SeedSectionsAsync()
    {
        var doc = ReadResource<JsonElement>("sections.json");
        var templates = (await _db.WorkflowTemplates.Select(t => t.Code).ToListAsync()).ToHashSet();
        foreach (var el in doc.GetProperty("workflowTemplates").EnumerateArray())
        {
            var code = el.GetProperty("code").GetString()!;
            if (!templates.Add(code)) continue;
            var stages = JsonSerializer.Deserialize<List<WorkflowStage>>(el.GetProperty("stages").GetRawText(), Json)!;
            _db.WorkflowTemplates.Add(new LabWorkflowTemplate { Code = code, Name = el.GetProperty("name").GetString()!, Stages = stages });
        }
        var sections = (await _db.Sections.Select(s => s.Code).ToListAsync()).ToHashSet();
        var divisions = (await _db.Divisions.AsNoTracking().Select(d => new { d.Code, d.Id }).ToListAsync()).GroupBy(d => d.Code).ToDictionary(g => g.Key, g => g.First().Id);
        foreach (var el in doc.GetProperty("sections").EnumerateArray())
        {
            var s = JsonSerializer.Deserialize<LabSection>(el.GetRawText(), Json)!;
            if (!sections.Add(s.Code)) continue;
            s.Id = _demoTenant && Str(el, "id") is { } jsonId ? jsonId : SeedId("section:" + s.Code);
            s.DepartmentId = Str(el, "departmentCode") is { } dc && divisions.TryGetValue(dc, out var divisionId) ? divisionId : null;
            _db.Sections.Add(s);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedTestsAndProfilesAsync()
    {
        var bm = await _db.BiomaterialTypes.AsNoTracking().ToDictionaryAsync(b => b.Code, b => b.Id);
        var tubes = await _db.TubeTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.Id);
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        foreach (var el in ReadResource<List<JsonElement>>("tests.json"))
        {
            var t = JsonSerializer.Deserialize<LabTestDefinition>(el.GetRawText(), Json)!;
            if (tests.ContainsKey(t.Code)) continue;
            t.Id = SeedId("test:" + t.Code);
            t.BiomaterialTypeId = bm[el.GetProperty("biomaterialCode").GetString()!];
            t.TubeTypeId = tubes[el.GetProperty("tubeCode").GetString()!];
            if (el.TryGetProperty("labSectionCode", out var sc) && sc.ValueKind == JsonValueKind.String && sections.TryGetValue(sc.GetString()!, out var sid)) t.LabSectionId = sid;
            if (el.TryGetProperty("dropdownOptions", out var opts) && opts.ValueKind == JsonValueKind.Array) t.DropdownOptions = opts.EnumerateArray().Select(o => o.GetString() ?? "").ToList();
            tests[t.Code] = t.Id;
            _db.Tests.Add(t);
        }
        var org = ReadResource<JsonElement>("org.json");
        var services = org.GetProperty("services").EnumerateArray().ToList();
        var catalog = await _db.ServiceCatalog.AsNoTracking().Where(s => s.Code != null).ToDictionaryAsync(s => s.Code!, s => s.Id);
        var organizationServiceIds = (await _db.OrganizationServices.Select(s => s.Id).ToListAsync()).ToHashSet();
        var profiles = (await _db.Profiles.Select(p => p.Code).ToListAsync()).ToHashSet();
        foreach (var el in ReadResource<List<JsonElement>>("profiles.json"))
        {
            var p = JsonSerializer.Deserialize<LabTestProfile>(el.GetRawText(), Json)!;
            if (!profiles.Add(p.Code)) continue;
            p.Id = SeedId("profile:" + p.Code);
            p.Items = new();
            p.DefaultBiomaterialTypeId = bm[el.GetProperty("biomaterialCode").GetString()!];
            p.DefaultTubeTypeId = tubes[el.GetProperty("tubeCode").GetString()!];
            foreach (var it in el.GetProperty("items").EnumerateArray())
            {
                var code = it.GetProperty("testCode").GetString()!;
                p.Items.Add(new LabTestProfileItem { Id = SeedId($"profile-item:{p.Code}:{code}"), ProfileId = p.Id, TestId = tests[code], DisplayOrder = it.GetProperty("displayOrder").GetInt32(), IsRequired = it.GetProperty("isRequired").GetBoolean() });
            }
            var svc = services.FirstOrDefault(s => s.GetProperty("labProfileCode").GetString() == p.Code);
            if (svc.ValueKind == JsonValueKind.Object)
            {
                var serviceId = svc.GetProperty("id").GetString()!;
                if (organizationServiceIds.Contains(serviceId)) { p.OrganizationServiceId = serviceId; p.Price = svc.GetProperty("price").GetDecimal(); }
                if (catalog.TryGetValue(svc.GetProperty("code").GetString()!, out var catalogId)) p.EhealthServiceCatalogServiceId = catalogId;
            }
            _db.Profiles.Add(p);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedReferenceLayersAsync()
    {
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        var ids = (await _db.ReferenceLayers.Select(l => l.Id).ToListAsync()).ToHashSet();
        foreach (var l in ReadResource<List<LabReferenceLayer>>("reference_layers.json"))
        {
            var id = _demoTenant && Guid.TryParse(l.Id, out _) ? l.Id : SeedId("layer:" + l.Id);
            if (!ids.Add(id)) continue;
            l.Id = id;
            l.TestId = tests.TryGetValue(l.TestCode, out var testId) ? testId : null;
            _db.ReferenceLayers.Add(l);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedReflexRulesAsync()
    {
        var existing = (await _db.ReflexRules.Select(r => new { r.TriggerTestCode, r.ReflexTestCode }).ToListAsync()).Select(r => (r.TriggerTestCode, r.ReflexTestCode)).ToHashSet();
        foreach (var r in ReadResource<List<LabReflexRule>>("reflex_rules.json"))
        {
            if (!existing.Add((r.TriggerTestCode, r.ReflexTestCode))) continue;
            r.Id = SeedId($"reflex:{r.TriggerTestCode}:{r.ReflexTestCode}");
            _db.ReflexRules.Add(r);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedMicrobiologyAsync()
    {
        var m = ReadResource<JsonElement>("microbiology.json");
        await AddSharedAsync(_db.Organisms, JsonSerializer.Deserialize<List<LabMicroOrganism>>(m.GetProperty("organisms").GetRawText(), Json)!, x => x.Code);
        await AddSharedAsync(_db.Antibiotics, JsonSerializer.Deserialize<List<LabAntibiotic>>(m.GetProperty("antibiotics").GetRawText(), Json)!, x => x.Code);
        await _db.SaveChangesAsync();
        var orgs = await _db.Organisms.AsNoTracking().ToDictionaryAsync(o => o.Code, o => o.Id);
        var abs = await _db.Antibiotics.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var fresh = !await _db.EucastBreakpoints.AnyAsync();
        var added = false;
        foreach (var el in m.GetProperty("breakpoints").EnumerateArray())
        {
            if (!fresh && !(el.TryGetProperty("ensure", out var en) && en.ValueKind == JsonValueKind.True)) continue;
            if (!orgs.TryGetValue(el.GetProperty("organismCode").GetString()!, out var oid) || !abs.TryGetValue(el.GetProperty("antibioticCode").GetString()!, out var aid)) continue;
            if (!fresh && await _db.EucastBreakpoints.AnyAsync(b => b.OrganismId == oid && b.AntibioticId == aid)) continue;
            var bp = JsonSerializer.Deserialize<LabEucastBreakpoint>(el.GetRawText(), Json)!;
            bp.OrganismId = oid; bp.AntibioticId = aid;
            bp.Id = SeedId($"bp:{bp.OrganismId}:{bp.AntibioticId}:{bp.EucastVersion}");
            _db.EucastBreakpoints.Add(bp); added = true;
        }
        if (added) await _db.SaveChangesAsync();
    }

    private async Task SeedAnalyzersAsync()
    {
        var a = ReadResource<JsonElement>("analyzers.json");
        var keys = (await _db.Connectors.Select(c => c.InstallKey).ToListAsync()).ToHashSet();
        foreach (var el in a.GetProperty("connectors").EnumerateArray())
        {
            var installKey = el.GetProperty("installKey").GetString()!;
            if (!keys.Add(installKey)) continue;
            _db.Connectors.Add(new LabConnectorInstallation { Id = Str(el, "id") ?? SeedId("connector:" + installKey), Name = el.GetProperty("name").GetString()!, InstallKey = installKey, Status = el.GetProperty("status").GetString()! });
        }
        await _db.SaveChangesAsync();
        var types = await _db.AnalyzerTypes.ToDictionaryAsync(t => t.Code, t => t.Id);
        var codes = (await _db.Analyzers.Select(x => x.Code).ToListAsync()).ToHashSet();
        foreach (var el in a.GetProperty("analyzers").EnumerateArray())
        {
            var an = JsonSerializer.Deserialize<LabAnalyzer>(el.GetRawText(), Json)!;
            if (!codes.Add(an.Code)) continue;
            an.Id = Str(el, "id") ?? SeedId("analyzer:" + an.Code);
            an.AnalyzerTypeId = types[el.GetProperty("analyzerTypeCode").GetString()!];
            var installKey = Str(el, "connectorInstallKey");
            an.ConnectorId = installKey == null ? null : (await _db.Connectors.Where(c => c.InstallKey == installKey).Select(c => c.Id).SingleOrDefaultAsync()
                ?? throw new InvalidOperationException($"Аналізатор {an.Code}: коннектор з ключем {installKey} не знайдено"));
            var departmentCode = Str(el, "departmentCode");
            an.DepartmentId = departmentCode == null ? null : (await _db.Divisions.Where(d => d.Code == departmentCode).Select(d => d.Id).SingleOrDefaultAsync()
                ?? throw new InvalidOperationException($"Аналізатор {an.Code}: підрозділ з кодом {departmentCode} не знайдено"));
            an.ParameterMap = el.GetProperty("parameterMap").EnumerateArray().Select(m => new LabAnalyzerParameterMap
            {
                Id = SeedId($"parameter-map:{an.Code}:{m.GetProperty("analyzerCode").GetString()}"),
                AnalyzerId = an.Id, AnalyzerCode = m.GetProperty("analyzerCode").GetString()!, TestCode = m.GetProperty("testCode").GetString()!,
                Factor = m.TryGetProperty("factor", out var f) ? f.GetDouble() : 1.0, Offset = m.TryGetProperty("offset", out var o) ? o.GetDouble() : 0.0,
                UnitOverride = m.TryGetProperty("unitOverride", out var u) ? u.GetString() : null
            }).ToList();
            _db.Analyzers.Add(an);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedQcMaterialsAsync()
    {
        var ids = (await _db.QcMaterials.Select(m => m.Id).ToListAsync()).ToHashSet();
        foreach (var el in ReadResource<List<JsonElement>>("qc_materials.json"))
        {
            var m = JsonSerializer.Deserialize<LabQcMaterial>(el.GetRawText(), Json)!;
            if (!ids.Add(m.Id)) continue;
            var analyzerCode = Str(el, "analyzerCode") ?? throw new InvalidOperationException($"Контрольний матеріал {m.LotNumber}: analyzerCode не задано");
            m.AnalyzerId = await _db.Analyzers.Where(a => a.Code == analyzerCode).Select(a => a.Id).SingleOrDefaultAsync()
                ?? throw new InvalidOperationException($"Контрольний матеріал {m.LotNumber}: аналізатор з кодом {analyzerCode} не знайдено");
            m.ExpiryDate = DateTime.SpecifyKind(m.ExpiryDate, DateTimeKind.Utc);
            if (m.OpenedAt.HasValue) m.OpenedAt = DateTime.SpecifyKind(m.OpenedAt.Value, DateTimeKind.Utc);
            m.Targets = el.GetProperty("targets").EnumerateArray().Select(te =>
            {
                var t = JsonSerializer.Deserialize<LabQcTarget>(te.GetRawText(), Json)!;
                t.Id = Str(te, "id") ?? SeedId($"qc-target:{m.Id}:{t.TestCode}");
                t.QcMaterialId = m.Id;
                return t;
            }).ToList();
            _db.QcMaterials.Add(m);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedContainerTypesAsync()
    {
        var codes = (await _db.ContainerTypes.Select(t => t.Code).ToListAsync()).ToHashSet();
        LabTransportContainerType T(string code, string name, int capacity, double? min, double? max, bool reusable) =>
            new() { Id = SeedId("container-type-" + code), Code = code, Name = name, Capacity = capacity, TempMinC = min, TempMaxC = max, IsReusable = reusable };
        foreach (var t in new[]
        {
            T("TB-24", "Термобокс на 24 місця", 24, 2, 8, true),
            T("TB-48", "Термобокс на 48 місць", 48, 2, 8, true),
            T("BAG-12", "Термосумка на 12 місць", 12, 2, 8, true),
            T("AMB-24", "Контейнер кімнатної температури на 24 місця", 24, 15, 25, true),
            T("PKG-10", "Одноразовий пакет на 10 місць", 10, 2, 8, false)
        })
            if (codes.Add(t.Code)) _db.ContainerTypes.Add(t);
        await _db.SaveChangesAsync();
    }

    private async Task RepairPathologyReferenceAsync()
    {
        if (!await _db.PathMaterialTypes.AnyAsync()) return;
        const string oldEndo = "Ендометрій · зскрібок", newEndo = "Ендометрій · зіскрібок";
        var endo = await _db.PathTemplates.FirstOrDefaultAsync(t => t.Name == oldEndo);
        if (endo != null)
        {
            endo.Name = newEndo;
            endo.Macro = endo.Macro?.Replace("Зскрібок", "Зіскрібок");
            if ((endo.Micro ?? "").Trim() == "{x}") endo.Micro = "Фрагменти ендометрію: {x}. Атипія та злоякісні клітини: {y}.";
            foreach (var r in await _db.PathReferrals.Where(r => r.TemplateName == oldEndo).ToListAsync()) r.TemplateName = newEndo;
        }
        var node = await _db.PathTemplates.FirstOrDefaultAsync(t => t.Name == "Лімфатичний вузол · сторожовий");
        if (node?.Macro != null && node.Macro.Contains("1,2×0,8×0,6")) node.Macro = node.Macro.Replace("1,2×0,8×0,6", "{a}×{b}×{c}");
        const string dims = "{a}×{b}×{c}", dimsNew = "{довжина}×{ширина}×{висота}";
        var renames = new Dictionary<string, (string From, string To)[]>
        {
            ["Молочна залоза · секторальна резекція"] = new[] { (dims, dimsNew), ("{t}", "{тубули}"), ("{p}", "{поліморфізм}"), ("{m}", "{мітози}"), ("{s}", "{сума балів}"), ("{lvi}", "{наявність ЛВІ}"), ("{dcis}", "{компонент in situ}"), ("{r}", "{стан країв}") },
            ["Лімфатичний вузол · сторожовий"] = new[] { (dims, dimsNew), ("{ln}", "{опис лімфовузла}") },
            ["Сечовий міхур · ТУР-біопсія"] = new[] { ("{g}", "{ступінь}"), ("{inv}", "{глибина інвазії}"), ("{mp}", "{наявність м’язової оболонки}") },
            ["Шлунок · резекція"] = new[] { ("{a}", "{довжина малої кривизни}"), ("{b}", "{довжина великої кривизни}"), ("{c}", "{розміри пухлини}"), ("{g}", "{ступінь}"), ("{inv}", "{глибина інвазії}") },
            ["Шкіра · ексцизійна біопсія"] = new[] { (dims, dimsNew), ("{d}", "{розмір утворення}"), ("{x}", "{опис ураження}"), ("{r}", "{стан країв}") },
            ["Ендометрій · зіскрібок"] = new[] { ("{a}", "{об’єм}"), ("{x}", "{опис фрагментів}"), ("{y}", "{наявність атипії}") }
        };
        var tplNames = renames.Keys.ToList();
        foreach (var t in await _db.PathTemplates.Where(t => tplNames.Contains(t.Name)).ToListAsync())
            foreach (var (from, to) in renames[t.Name]) { t.Macro = t.Macro?.Replace(from, to); t.Micro = t.Micro?.Replace(from, to); }
        foreach (var o in await _db.PathObjects.Where(o => o.Description != null && (o.Description.Contains("Зскрібок") || o.Description.Contains("зскрібок"))).ToListAsync())
            o.Description = o.Description!.Replace("Зскрібок", "Зіскрібок").Replace("зскрібок", "зіскрібок");
        var cito = await _db.PathMaterialTypes.FirstOrDefaultAsync(t => t.Code == "CITO");
        if (cito != null && cito.Name == "Біопсія термінова (інтраопераційна)") cito.Name = "Термінова інтраопераційна (CITO)";
        if (!await _db.PathMaterialTypes.AnyAsync(t => t.Code == "CYTO"))
            _db.PathMaterialTypes.Add(new LabPathMaterialType { Id = SeedId("path-kind:CYTO"), Code = "CYTO", Name = "Цитологічне дослідження", SlaDays = 3, ServiceGroup = "21729", BasePrice = PathPrices.Defaults.First(d => d.Code == "CYTO_SLIDE").Default });
        await _db.SaveChangesAsync();
    }

    private async Task SeedPathologyAsync()
    {
        await RepairPathologyReferenceAsync();
        if (await _db.PathMaterialTypes.AnyAsync()) return;
        var m = ReadResource<JsonElement>("pathology.json");
        List<T> Read<T>(string name) => JsonSerializer.Deserialize<List<T>>(m.GetProperty(name).GetRawText(), Json)!;
        foreach (var t in Read<LabPathTemplate>("templates")) { t.Id = SeedId("path-tpl:" + t.Name); _db.PathTemplates.Add(t); }
        foreach (var i in Read<LabIcdo>("icdo")) { i.Id = SeedId($"icdo:{i.Axis}:{i.Code}"); _db.Icdo.Add(i); }
        foreach (var x in Read<LabStainMethod>("stains")) { x.Id = SeedId("stain:" + x.Code); _db.StainMethods.Add(x); }
        foreach (var r in Read<LabIhcReflexRule>("reflexRules")) { r.Id = SeedId($"ihc-reflex:{r.TopoFrom}:{r.MorphCodes}"); _db.IhcReflexRules.Add(r); }
        foreach (var t in Read<LabPathMaterialType>("materialTypes")) { t.Id = SeedId("path-kind:" + t.Code); _db.PathMaterialTypes.Add(t); }
        foreach (var f in Read<LabFixative>("fixatives")) { f.Id = SeedId("fixative:" + f.Name); _db.Fixatives.Add(f); }
        foreach (var r in Read<LabPathRejectReason>("rejectReasons")) { r.Id = SeedId("path-reject:" + r.Code); _db.PathRejectReasons.Add(r); }
        await _db.SaveChangesAsync();
    }

    private async Task SeedFirstStartFillsAsync()
    {
        if (!await _db.PathCytoItems.AnyAsync())
        {
            var order = 0;
            foreach (var (code, name) in PathCytology.DefaultMaterials) _db.PathCytoItems.Add(new LabPathCytoItem { Id = SeedId($"cyto-item:{CytoItemKinds.Material}:{code}"), Kind = CytoItemKinds.Material, Code = code, Name = name, SortOrder = ++order });
            order = 0;
            foreach (var (code, name) in PathCytology.DefaultAdequacy) _db.PathCytoItems.Add(new LabPathCytoItem { Id = SeedId($"cyto-item:{CytoItemKinds.Adequacy}:{code}"), Kind = CytoItemKinds.Adequacy, Code = code, Name = name, SortOrder = ++order });
            order = 0;
            foreach (var c in PathCytology.DefaultCategories) _db.PathCytoItems.Add(new LabPathCytoItem { Id = SeedId($"cyto-item:{CytoItemKinds.Category}:{c.Code}"), Kind = CytoItemKinds.Category, Code = c.Code, Name = c.Name, IsHigh = c.High, IsNormal = c.Normal, Materials = string.Join(",", c.Materials), SortOrder = ++order });
        }
        if (!await _db.PathPriceItems.AnyAsync())
            foreach (var (code, name, def) in PathPrices.Defaults) _db.PathPriceItems.Add(new LabPathPrice { Id = SeedId("path-price:" + code), Code = code, Name = name, Amount = def });
        if (!await _db.ReportTemplates.AnyAsync())
        {
            _db.ReportTemplates.Add(new LabReportTemplate { Id = SeedId("report-template:final"), Variant = "final", Version = 1, Name = "Основний бланк", IsActive = true });
            _db.ReportTemplates.Add(new LabReportTemplate { Id = SeedId("report-template:preliminary"), Variant = "preliminary", Version = 1, Name = "Попередній бланк", IsActive = true });
            _db.ReportTemplates.Add(new LabReportTemplate { Id = SeedId("report-template:cito"), Variant = "cito", Version = 1, Name = "Бланк CITO", IsActive = true });
        }
        if (_db.ChangeTracker.HasChanges()) await _db.SaveChangesAsync();
    }

    private async Task SeedCountersAsync()
    {
        if (!await _db.Sequences.AnyAsync(s => s.Key == TubeBarcodeGenerator.CounterCode))
            _db.Sequences.Add(new TnSequence { Key = TubeBarcodeGenerator.CounterCode, ScopeKey = NumeratorService.AllScope, Value = 4800 });
        if (!await _db.Numerators.AnyAsync(n => n.Code == NumeratorService.OrderNumerator))
        {
            var mask = (await _db.Settings.AsNoTracking().FirstOrDefaultAsync())?.OrderNumberMask ?? "{yyMM}-{000000}";
            _db.Numerators.Add(new LabNumerator { Code = NumeratorService.OrderNumerator, Name = "Номер замовлення", Mask = mask, CurrentValue = 0, ResetByPeriod = true });
        }
        if (!await _db.Numerators.AnyAsync(n => n.Code == NumeratorService.ManifestNumerator))
            _db.Numerators.Add(new LabNumerator { Code = NumeratorService.ManifestNumerator, Name = "Номер маніфесту логістики", Mask = "MAN-{yyMMdd}-{0000}", ResetByPeriod = true });
        if (!await _db.Numerators.AnyAsync(n => n.Code == NumeratorService.BatchNumerator))
            _db.Numerators.Add(new LabNumerator { Code = NumeratorService.BatchNumerator, Name = "Код робочого листа", Mask = "WL-{yyMMdd}-{000}", ResetByPeriod = true });
        await _db.SaveChangesAsync();
    }

    /// <summary>Один запасний адрес МІС. Повторний виклик не змінює збережене значення.</summary>
    private async Task EnsureMisDefaultBaseUrlAsync()
    {
        var id = MisBaseAddress.SettingId;
        if (await _db.ApplicationSettings.AnyAsync(s => s.Id == id || s.Name == MisBaseAddress.SettingName)) return;
        _db.ApplicationSettings.Add(new SysApplicationSetting
        {
            Id = id,
            RecordState = RecordStates.Active,
            Caption = MisBaseAddress.SettingCaption,
            Name = MisBaseAddress.SettingName,
            Type = "System.String",
            TypeName = "System.String",
            IsEnabled = true,
            Value = MisBaseAddress.DefaultValue
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>Ролі та спеціальності ЄСОЗ з літералів SQL evomis. Повторний виклик не дублює рядки.</summary>
    public async Task SeedEhealthCatalogAsync()
    {
        var catalog = ReadResource<JsonElement>("ehealth_catalog.json");
        await AddMissingSpecialitiesAsync(catalog);
        await AddMissingDictionariesAsync(catalog);
        await AddMissingRolesAsync(catalog);
        if (_db.ChangeTracker.HasChanges()) await _db.SaveChangesAsync();
    }

    private async Task AddMissingSpecialitiesAsync(JsonElement catalog)
    {
        var incoming = catalog.GetProperty("specialities").EnumerateArray().ToList();
        var ids = incoming.Select(s => s.GetProperty("id").GetString()!).ToList();
        var existing = await _db.Specialities.AsNoTracking().Where(s => ids.Contains(s.Id)).Select(s => s.Id).ToListAsync();
        var known = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var el in incoming)
        {
            var id = el.GetProperty("id").GetString()!;
            if (!known.Add(id)) continue;
            _db.Specialities.Add(new CdnSpeciality
            {
                Id = id,
                RecordState = el.GetProperty("recordState").GetInt32(),
                Caption = Str(el, "caption"),
                Description = Str(el, "description"),
                ParentId = Str(el, "parentId"),
                Code = Str(el, "code"),
                Gender = el.GetProperty("gender").GetInt32(),
                Maturity = el.GetProperty("maturity").GetInt32(),
                ForTelemedicine = el.GetProperty("forTelemedicine").GetBoolean()
            });
        }
    }

    private async Task AddMissingDictionariesAsync(JsonElement catalog)
    {
        var incoming = catalog.GetProperty("dictionaries").EnumerateArray().ToList();
        var ids = incoming.Select(s => s.GetProperty("id").GetString()!).ToList();
        var existing = await _db.EhdDictionaries.AsNoTracking().Where(d => ids.Contains(d.Id)).Select(d => d.Id).ToListAsync();
        var known = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var el in incoming)
        {
            var id = el.GetProperty("id").GetString()!;
            if (!known.Add(id)) continue;
            _db.EhdDictionaries.Add(new EhdDictionary
            {
                Id = id,
                RecordState = el.GetProperty("recordState").GetInt32(),
                Caption = Str(el, "caption"),
                Name = Str(el, "name"),
                IsActive = el.GetProperty("isActive").GetBoolean(),
                Code = Str(el, "code"),
                Value = Str(el, "value"),
                IsOwn = el.GetProperty("isOwn").GetBoolean(),
                Hidden = el.GetProperty("hidden").GetBoolean()
            });
        }
    }

    private async Task AddMissingRolesAsync(JsonElement catalog)
    {
        var roles = catalog.GetProperty("roles").EnumerateArray().Select(el => new
        {
            Code = el.GetProperty("code").GetString()!,
            Caption = el.GetProperty("caption").GetString()!,
            ValueType = el.GetProperty("valueType").GetInt32(),
            SettingCaption = el.GetProperty("settingCaption").GetString()!,
            Value = el.GetProperty("value").GetString()!
        }).ToList();
        var ids = roles.Select(r => DeterministicGuid.For("EhealthRoles:" + r.Code)).ToList();
        var storedEnums = await _db.EnumRecords.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, StringComparer.OrdinalIgnoreCase);
        var settingIds = await _db.ApplicationSettings.AsNoTracking().Where(s => ids.Contains(s.Id)).Select(s => s.Id).ToListAsync();
        var knownSettings = settingIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            var id = DeterministicGuid.For("EhealthRoles:" + role.Code);
            if (storedEnums.TryGetValue(id, out var stored))
            {
                if (stored.ValueType != role.ValueType) stored.ValueType = role.ValueType;
            }
            else
                _db.EnumRecords.Add(new CmnEnumRecord { Id = id, RecordState = RecordStates.Active, Caption = role.Caption, EnumType = "EhealthRoles", Code = role.Code, ValueType = role.ValueType });
            if (knownSettings.Add(id))
                _db.ApplicationSettings.Add(new SysApplicationSetting
                {
                    Id = id, RecordState = RecordStates.Active, Caption = role.SettingCaption, Name = "EhealthRoles:" + role.Code,
                    Type = "System.String", TypeName = "Core.Security.Models.Profile", IsEnabled = true, Value = role.Value
                });
        }
    }
}

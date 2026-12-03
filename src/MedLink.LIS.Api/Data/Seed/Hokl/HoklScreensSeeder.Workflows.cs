// Сценарії F3, що виконуються справжніми сервісами ЛІС: маршрути кур'єра й маніфести, зовнішні лабораторії, цитологія, погодження страхової,
// планшетні серії ПЛР/ІФА, вхідні направлення МІС.
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed partial class HoklScreensSeeder
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    /// <summary>Пацієнти історії ХОКЛ без тимчасових карток масового надходження.</summary>
    private async Task<List<OrdPatient>> RealPatientsAsync(int skip, int take, string? sex = null)
    {
        var temp = await MassCasualtyService.TemporaryPatientIdsAsync(_db);
        var q = _db.Patients.AsNoTracking().Where(p => !temp.Contains(p.Id) && p.Caption != null && !p.Caption.StartsWith("Невідом"));
        if (sex != null) q = q.Where(p => p.Sex == sex);
        return await q.OrderBy(p => p.Id).Skip(skip).Take(take).ToListAsync();
    }

    /// <summary>Свіжі прийняті проби історії (без патоморфології й направлень МІС).</summary>
    private async Task<List<(string Id, string Barcode, DateTime At)>> RecentSamplesAsync(int skip, int take)
    {
        var rows = await _db.Samples.AsNoTracking().Where(s => s.Status == SampleStatuses.Received && s.ReceivedAt != null && s.Order!.PathologyKind == null && s.Order.LabDepartment == null && s.Order.MisReferralId == null)
            .OrderByDescending(s => s.ReceivedAt).Skip(skip).Take(take).Select(s => new { s.Id, s.Barcode, At = s.ReceivedAt!.Value }).ToListAsync();
        return rows.Select(r => (r.Id, r.Barcode, r.At)).ToList();
    }

    // ------------------------------------------------------------------ маршрути кур'єра і маніфести

    private async Task<int> SeedLogisticsAsync()
    {
        var pre = _services.GetRequiredService<PreanalyticsService>();
        var courier = Emp("courier");
        var routes = new (string Code, string Name, string[] Stops, string Dest)[]
        {
            ("KUR-01", "Стаціонар: хірургічні відділення — КДЛ", new[] { "SURG", "TRAUMA", "NSURG", "VASC" }, HoklData.LabKdl),
            ("KUR-02", "Інтенсивна терапія й кардіологія — КДЛ", new[] { "ICU-S", "ICU-N", "CARD", "STROKE" }, HoklData.LabKdl),
            ("KUR-03", "Приймальне відділення — ургентна лабораторія", new[] { "EMD", "NICU", "XRAY" }, HoklData.LabUrgent),
            ("KUR-04", "Терапевтичні відділення й поліклініка — КДЛ", new[] { "THER", "ENDO", "GASTR", "POLY" }, HoklData.LabKdl)
        };
        var made = new List<(string Id, string Code, string[] Stops, string Dest)>();
        foreach (var r in routes)
        {
            var existing = await _db.CourierRoutes.AsNoTracking().FirstOrDefaultAsync(x => x.Code == r.Code);
            if (existing != null) { made.Add((existing.Id, r.Code, r.Stops, r.Dest)); continue; }
            var points = r.Stops.Where(s => _div.ContainsKey(s)).Select((s, i) => new CourierRoutePointRequest { DepartmentId = _div[s], PlannedOffsetMinutes = i * 12 }).ToList();
            points.Add(new CourierRoutePointRequest { DepartmentId = Div(r.Dest), PlannedOffsetMinutes = points.Count * 12 + 10 });
            if (points.Count < 2) continue;
            var dto = JsonSerializer.SerializeToElement(await pre.CreateRouteAsync(new CourierRouteRequest
            {
                Code = r.Code, Name = r.Name, CourierEmployeeId = courier, MaxTransitMinutes = 90, Points = points
            }), WebJson);
            made.Add((dto.GetProperty("id").GetString()!, r.Code, r.Stops, r.Dest));
        }
        if (made.Count == 0) throw new InvalidOperationException("Маршрути кур'єра не створено: немає відділень");

        var samples = await RecentSamplesAsync(60, 140);
        if (samples.Count < 20) throw new InvalidOperationException("Недостатньо проб для маршрутних листів");
        var courierEmp = await _db.Employees.AsNoTracking().FirstAsync(e => e.Id == courier);
        var courierName = courierEmp.Caption ?? "Кур'єр";
        var now = DateTime.UtcNow;
        var plan = new (int Route, string Status, double HoursAgo, int Count)[]
        {
            (2, "RECEIVED", 1.2, 6), (0, "RECEIVED", 3.0, 5), (1, "RECEIVED", 5.5, 4), (3, "RECEIVED", 7.0, 5), (0, "RECEIVED", 26, 6), (2, "RECEIVED", 27, 4),
            (1, "IN_TRANSIT", 0.4, 4), (3, "DISPATCHED", 0.25, 3), (0, "CREATED", 0.1, 4)
        };
        var cursor = 0;
        var added = 0;
        foreach (var p in plan)
        {
            var route = made[p.Route % made.Count];
            var id = Id($"manifest:{added}");
            if (await _db.Logistics.AnyAsync(m => m.Id == id)) { added++; continue; }
            var origin = route.Stops.Where(s => _div.ContainsKey(s)).Select(s => _div[s]).FirstOrDefault() ?? Div(route.Dest);
            var at = now.AddHours(-p.HoursAgo);
            var m = new LabSampleLogistics
            {
                Id = id, ManifestNumber = await _numerators.NextManifestNumberAsync(at), OriginDepartmentId = origin, DestinationDepartmentId = Div(route.Dest), RouteId = route.Id,
                CourierName = courierName, CourierPhone = "+380 57 700-11-22", Status = p.Status, DispatchedAt = p.Status == "CREATED" ? null : at, DispatchedById = p.Status == "CREATED" ? null : courier,
                TemperatureDispatch = 4.2 + (added % 3) * 0.6
            };
            if (p.Status == "RECEIVED") { m.ReceivedAt = at.AddMinutes(38 + added * 3); m.ReceivedById = Emp("tech2"); m.TemperatureReceipt = 5.0 + (added % 4) * 0.4; }
            m.Notes = p.Status == "CREATED" ? "Чернетка: пробірки з відділення, що чекають кур'єра" : null;
            foreach (var s in samples.Skip(cursor).Take(p.Count))
                m.Items.Add(new LabSampleLogisticsItem { Id = Id($"manifest-item:{added}:{s.Id}"), LogisticsId = id, SampleId = s.Id, Barcode = s.Barcode, Status = p.Status == "RECEIVED" ? "RECEIVED" : "EN_ROUTE" });
            cursor += p.Count;
            _db.Logistics.Add(m);
            if (p.Status is "RECEIVED" or "IN_TRANSIT")
            {
                var stops = route.Stops.Where(s => _div.ContainsKey(s)).ToList();
                var i = 0;
                foreach (var s in stops.Take(p.Status == "RECEIVED" ? stops.Count : Math.Max(1, stops.Count / 2)))
                {
                    _db.CourierCheckpoints.Add(new LabCourierCheckpoint
                    {
                        Id = Id($"checkpoint:{added}:{s}"), ManifestId = id, DepartmentId = _div[s], Kind = "STOP", ScannedAt = at.AddMinutes(8 + i * 9), ScannedById = courier, Temperature = 4.4 + i * 0.3,
                        Latitude = 49.9935 + i * 0.004 + added * 0.0007, Longitude = 36.2304 + i * 0.006 - added * 0.0005, Note = i == 0 ? "Забрано пробірки" : null
                    });
                    i++;
                }
                if (p.Status == "RECEIVED")
                    _db.CourierCheckpoints.Add(new LabCourierCheckpoint
                    {
                        Id = Id($"checkpoint:{added}:dest"), ManifestId = id, DepartmentId = Div(route.Dest), Kind = "STOP", ScannedAt = m.ReceivedAt!.Value.AddMinutes(-2), ScannedById = courier,
                        Temperature = m.TemperatureReceipt, Latitude = 49.9935, Longitude = 36.2304, Note = "Передано в лабораторію"
                    });
            }
            added++;
        }
        await _db.SaveChangesAsync();
        return added + made.Count;
    }

    // ------------------------------------------------------------------ довідник зовнішніх лабораторій

    private async Task<int> SeedPerformersAsync()
    {
        var so = _services.GetRequiredService<SendOutService>();
        var changed = 0;
        // Реальні назви виконавців базового довідника замінюємо вигаданими: демонстраційна організація не називає живих компаній
        foreach (var p in await _db.Performers.Where(x => x.Name.Contains("Сінево")).ToListAsync())
        {
            if (!await _db.Performers.AnyAsync(x => x.Code == "DIALAB")) p.Code = "DIALAB";
            p.Name = "ТОВ «Діалаб Україна»";
            p.ReportNote = "Дослідження виконано: ТОВ «Діалаб Україна», ліцензія МОЗ № 000-ДЛ";
            p.MedlinkProvider = null; p.Email = null; p.Phone = null; p.Edrpou = "00000001";
            changed++;
        }
        await _db.SaveChangesAsync();
        if (!await _db.Performers.AnyAsync(x => x.Code == "MEDREF"))
        {
            await so.SavePerformerAsync(null, new LabPerformer
            {
                Code = "MEDREF", Name = "Харківська референс-лабораторія «Медреф»", Kind = PerformerKinds.External, ExchangeMode = ExchangeModes.File, Edrpou = "00000002", LicenseNumber = "Ліцензія МОЗ № 000-МР",
                Address = "м. Харків, вул. Лабораторна, 12", Phone = "+380 57 700-33-44", Email = "lab@medref.example", ContractNumber = "Д-17/2026", ContractDate = DateTime.UtcNow.Date.AddMonths(-6), DefaultTatHours = 48,
                ReportNote = "Дослідження виконано: Харківська референс-лабораторія «Медреф»", IsActive = true
            });
            changed++;
        }
        return changed;
    }

    // ------------------------------------------------------------------ зовнішні лабораторії: реєстри відправки

    private async Task<int> SeedSendOutsAsync()
    {
        var so = _services.GetRequiredService<SendOutService>();
        var performer = await _db.Performers.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "MEDREF") ?? throw new InvalidOperationException("Немає лабораторії-виконавця");
        var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Order).Include(t => t.Sample)
            .Where(t => (t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.InAnalysis) && t.Result == null && t.PerformerId == null && t.Sample != null && t.Sample.Status == SampleStatuses.Received && t.Order!.PathologyKind == null && t.Order.LabDepartment == null
                        && t.Order.MisReferralId == null && !t.Order.IsUrgentCito && t.Order.ReleasedAt == null && t.Order.Status != OrderStatuses.Cancelled)
            .OrderByDescending(t => t.Order!.OrderDatetime).Take(300).ToListAsync();
        var picked = tests.GroupBy(t => t.TestId).Select(g => g.First()).Take(14).ToList();
        if (picked.Count < 6) throw new InvalidOperationException("Недостатньо незавершених тестів для відправки в зовнішню лабораторію");
        await ActAsAsync("admin");
        var pickedIds = picked.Select(t => t.Id).ToList();
        await _db.OrderTests.Where(t => pickedIds.Contains(t.Id)).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, OrderTestStatuses.Pending).SetProperty(t => t.AnalysisStartedAt, (DateTime?)null));

        var prices = picked.Select((t, i) => new PerformerTestRequest { TestId = t.TestId, ExternalCode = "М-" + t.TestCode, ExternalName = t.TestName, Cost = 90 + (i % 6) * 35, TatHours = i % 3 == 0 ? 24 : 48, IsActive = true }).ToList();
        await so.SetPerformerTestsAsync(performer.Id, prices);
        foreach (var t in picked) await so.RouteTestAsync(t.Id, new RouteTestRequest { PerformerId = performer.Id, Reason = "Показник виконує референс-лабораторія" });

        var created = 0;
        async Task Batch(IEnumerable<LabOrderTest> items, bool dispatch, bool accept, int results)
        {
            try
            {
                const string courier = "Кур'єр лабораторії «Медреф»";
                var dto = JsonSerializer.SerializeToElement(await so.CreateAsync(new CreateSendOutRequest { PerformerId = performer.Id, OrderTestIds = items.Select(t => t.Id).ToList(), CourierName = courier }), WebJson);
                var id = dto.GetProperty("id").GetString()!;
                created++;
                var batchNo = "МР-" + DateTime.UtcNow.ToString("yyMMdd") + "-" + created;
                if (dispatch) await so.DispatchAsync(id, new DispatchSendOutRequest { CourierName = courier, Temperature = 5.1, ExternalBatchNumber = batchNo });
                if (accept)
                {
                    await so.AcceptAsync(id, new AcceptSendOutRequest { ExternalBatchNumber = batchNo });
                    var full = JsonSerializer.SerializeToElement(await so.GetAsync(id), WebJson);
                    foreach (var it in full.GetProperty("items").EnumerateArray().Take(results))
                        try { await so.EnterResultAsync(it.GetProperty("id").GetString()!, new SendOutResultRequest { NumericValue = 4.6, Comment = "Результат зовнішньої лабораторії" }); }
                        catch (Exception ex) { _log.LogWarning(ex, "ХОКЛ F3: результат реєстру відправки не внесено"); _db.ChangeTracker.Clear(); }
                }
            }
            catch (Exception ex) { _log.LogWarning(ex, "ХОКЛ F3: реєстр відправки не сформовано"); _db.ChangeTracker.Clear(); await ActAsAsync("admin"); }
        }
        await Batch(picked.Take(5), true, true, 2);
        await Batch(picked.Skip(5).Take(3), true, false, 0);
        await Batch(picked.Skip(8).Take(2), false, false, 0);
        return picked.Count;
    }

    // ------------------------------------------------------------------ цитологія

    private async Task<int> SeedCytologyAsync()
    {
        if (await _db.Orders.AnyAsync(o => o.PathologyKind == PathKinds.Cyto)) return 0;
        var path = _services.GetRequiredService<PathologyService>();
        var sign = _services.GetRequiredService<EhealthSignService>();
        var women = await RealPatientsAsync(8, 10, "female");
        if (women.Count < 8) throw new InvalidOperationException("Недостатньо пацієнток для цитологічних справ");
        var now = DateTime.UtcNow;

        async Task<string> Create(int w, string dept, string doctor, double hoursAgo, int cycleDay)
        {
            await ActAsAsync("path-registrar");
            var dto = JsonSerializer.SerializeToElement(await path.CreateReferralAsync(new PathologyReferralRequest
            {
                PatientId = women[w].Id, Source = ReferralSources.Polyclinic, Kind = PathKinds.Cyto, CytoMaterial = "GYN", CycleDay = cycleDay, Department = dept, DoctorName = doctor,
                MedicalCardNo = "амб-" + (81200 + w), ClinicalData = "Профілактичний огляд, скринінг шийки матки.", ClinicalDiagnosis = "Z01.4 Гінекологічне обстеження",
                MarkingText = "Мазок з шийки матки",
                Objects = { new PathObjectRequest { Mark = "1", Description = "Мазок з шийки матки і цервікального каналу", Fixative = "Рідинна основа", TakenAt = now.AddHours(-hoursAgo - 0.3), Labeled = true } }
            }), WebJson);
            return dto.GetProperty("id").GetString()!;
        }
        async Task Accept(string id)
        {
            await ActAsAsync("path-registrar");
            var codes = await _db.PathObjects.Where(o => o.OrderId == id).Select(o => o.Barcode).ToListAsync();
            await path.AcceptAsync(id, new PathAcceptRequest { ScannedBarcodes = codes });
        }
        async Task Prepare(string id)
        {
            await ActAsAsync("histotech");
            var objs = await _db.PathObjects.Where(o => o.OrderId == id).OrderBy(o => o.DisplayOrder).Select(o => o.Id).ToListAsync();
            await path.PrepareAsync(id, new PathPrepareRequest { Note = "Рідинна основа", Objects = objs.Select(o => new PathPrepObject { ObjectId = o, Slides = { new PathPrepSlide { Method = "PAP" } } }).ToList() });
        }
        async Task ToMicroscopy(string id)
        {
            var r = await _db.PathReferrals.SingleAsync(x => x.OrderId == id);
            r.Stage = PathStages.Microscopy;
            foreach (var s in await _db.PathSlides.Where(s => s.OrderId == id).ToListAsync()) s.CoveredAt = now.AddMinutes(-50);
            await _db.SaveChangesAsync();
        }
        async Task Conclude(string id, string assessment, string category, string micro, string conclusion, bool signIt)
        {
            await ActAsAsync("pathologist");
            await path.ScreeningAsync(id, new PathScreeningRequest { Assessment = assessment });
            await path.SaveReportAsync(id, new PathReportRequest { Micro = micro, ConclusionText = conclusion, Adequacy = "SATISFACTORY", CytoCategory = category });
            if (signIt)
                try { await path.SignAsync(id, new PathSignRequest { Signer = await sign.TestCertificateAsync() }); }
                catch (Exception ex) { _log.LogWarning(ex, "ХОКЛ F3: цитологічний висновок не підписано"); _db.ChangeTracker.Clear(); }
        }

        var n = 0;
        var done = new (string Dept, string Doc, double Hours, int Cycle, string Assess, string Cat, string Micro, string Concl)[]
        {
            ("Консультативна поліклініка", "Мельник Н. І.", 96, 12, "NORMAL", "NILM", "Клітини плоского епітелію без ознак внутрішньоепітеліального ураження, змішана флора.", "Негативний щодо внутрішньоепітеліального ураження чи злоякісності."),
            ("Гінекологія", "Ткаченко І. В.", 72, 9, "NORMAL", "NILM", "Поверхневі й проміжні клітини плоского епітелію, запальні зміни помірні.", "Негативний щодо внутрішньоепітеліального ураження. Помірні запальні зміни."),
            ("Консультативна поліклініка", "Мельник Н. І.", 50, 14, "NORMAL", "NILM", "Клітини плоского епітелію без атипії.", "Негативний щодо внутрішньоепітеліального ураження чи злоякісності."),
            ("Гінекологія", "Ткаченко І. В.", 30, 11, "SUSPECT", "ASC-US", "Окремі клітини плоского епітелію з помірно збільшеними ядрами.", "Атипові клітини плоского епітелію невизначеного значення."),
            ("Консультативна поліклініка", "Мельник Н. І.", 26, 10, "SUSPECT", "LSIL", "Койлоцити, ядра збільшені, двоядерні клітини.", "Плоскоклітинне внутрішньоепітеліальне ураження низького ступеня.")
        };
        for (var i = 0; i < done.Length; i++)
        {
            var d = done[i];
            var id = await Create(i, d.Dept, d.Doc, d.Hours, d.Cycle);
            await Accept(id); await Prepare(id); await ToMicroscopy(id);
            await Conclude(id, d.Assess, d.Cat, d.Micro, d.Concl, true);
            n++;
        }
        var s1 = await Create(5, "Консультативна поліклініка", "Мельник Н. І.", 4, 13);
        await Accept(s1); await Prepare(s1); await ToMicroscopy(s1); n++;
        var s2 = await Create(6, "Гінекологія", "Ткаченко І. В.", 3, 8);
        await Accept(s2); await Prepare(s2); n++;
        var s3 = await Create(7, "Консультативна поліклініка", "Мельник Н. І.", 1.5, 15);
        await Accept(s3); n++;
        return n;
    }

    // ------------------------------------------------------------------ погодження страхової

    private async Task<int> SeedFinanceAsync()
    {
        var insurers = new (string Code, string Name, string Org, int Coverage, decimal Franchise)[]
        {
            ("INS-OBERIH", "ДМС «Оберіг-Комфорт»", "Страхова компанія «Оберіг»", 100, 0), ("INS-GARANT", "ДМС «Гарант-Мед Стандарт»", "Страхова компанія «Гарант-Мед»", 80, 150),
            ("INS-ZDN", "ДМС «Здоров'я нації»", "Страхова група «Здоров'я нації»", 90, 100)
        };
        var payers = new List<LabPayer>();
        foreach (var i in insurers)
        {
            var p = await _db.Payers.FirstOrDefaultAsync(x => x.Code == i.Code);
            if (p == null)
            {
                p = new LabPayer
                {
                    Id = Id("payer:" + i.Code), Code = i.Code, Name = i.Name, Kind = PayerKinds.Insurance, OrganizationName = i.Org, CoveragePct = i.Coverage, FranchiseAmount = i.Franchise, RequiresPolicy = true, RequiresAuthorization = true,
                    ContractNumber = "ДМС-" + i.Code[^3..] + "/2026", ContractDate = DateTime.UtcNow.Date.AddMonths(-8), ContractValidTo = DateTime.UtcNow.Date.AddMonths(16)
                };
                _db.Payers.Add(p);
            }
            payers.Add(p);
        }
        await _db.SaveChangesAsync();
        var patients = await RealPatientsAsync(20, 10);
        var tests = await _db.Tests.AsNoTracking().Where(t => t.Price > 0 && t.IsActive).OrderBy(t => t.Code).Select(t => new { t.Id, t.Code, t.Name, t.Price }).Take(60).ToListAsync();
        if (patients.Count < 8 || tests.Count < 10) throw new InvalidOperationException("Недостатньо пацієнтів чи послуг для погоджень страхової");
        var policies = new Dictionary<string, OrdPatientInsurance>();
        for (var i = 0; i < patients.Count; i++)
        {
            var payer = payers[i % payers.Count];
            var pol = await _db.PatientInsurances.FirstOrDefaultAsync(x => x.PatientCardId == patients[i].Id && x.PayerId == payer.Id);
            if (pol == null)
            {
                pol = new OrdPatientInsurance { Id = Id($"policy:{i}"), PatientCardId = patients[i].Id, PayerId = payer.Id, PolicyNumber = $"{payer.Code[4..7]}-2026-{104200 + i * 17}", ValidFrom = DateTime.UtcNow.Date.AddMonths(-5), ValidTo = DateTime.UtcNow.Date.AddMonths(7), IsActive = true };
                _db.PatientInsurances.Add(pol);
            }
            policies[patients[i].Id] = pol;
        }
        await _db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var counter = await _db.Preauths.CountAsync();
        var plan = new (string Status, double HoursAgo, int Items, string? Note)[]
        {
            (PreauthStatuses.Requested, 0.8, 3, "Планова госпіталізація, лабораторне обстеження"), (PreauthStatuses.Requested, 3, 2, null), (PreauthStatuses.Requested, 20, 4, "Прохання погодити позачергово"),
            (PreauthStatuses.Approved, 28, 3, null), (PreauthStatuses.Approved, 52, 2, null), (PreauthStatuses.Approved, 90, 5, null), (PreauthStatuses.Approved, 120, 3, "Погоджено частково"),
            (PreauthStatuses.Rejected, 46, 2, null), (PreauthStatuses.Rejected, 70, 3, null)
        };
        var added = 0;
        foreach (var r in plan)
        {
            var id = Id($"preauth:{added}");
            if (await _db.Preauths.AnyAsync(x => x.Id == id)) { added++; continue; }
            var patient = patients[added % patients.Count];
            var pol = policies[patient.Id];
            var at = now.AddHours(-r.HoursAgo);
            var picked = tests.Skip(added * 4 % (tests.Count - 6)).Take(r.Items).ToList();
            var requested = picked.Sum(t => t.Price);
            var partial = r.Note == "Погоджено частково";
            var approvedItems = partial ? picked.Take(Math.Max(1, picked.Count - 1)).ToList() : picked;
            var pre = new LabPreauth
            {
                Id = id, Number = $"PA-{at:yyMM}-{++counter:00000}", PayerId = pol.PayerId, PatientId = patient.Id, PatientInsuranceId = pol.Id, Status = r.Status, RequestedAmount = requested, RequestedAt = at,
                RequestedById = Emp("registrar"), Note = partial ? "Одну позицію не покрито програмою" : r.Note
            };
            if (r.Status == PreauthStatuses.Approved)
            {
                pre.DecidedAt = at.AddHours(2.5); pre.DecidedById = Emp("economist"); pre.ApprovedAmount = approvedItems.Sum(t => t.Price); pre.AuthorizationNumber = $"ГЛ-{at:yyMM}-{3100 + added * 7}"; pre.ValidTo = now.Date.AddDays(30 - (int)(r.HoursAgo / 24));
            }
            else if (r.Status == PreauthStatuses.Rejected)
            {
                pre.DecidedAt = at.AddHours(3); pre.DecidedById = Emp("economist"); pre.RejectReason = added == 7 ? "Послуги не входять до програми страхування" : "Поліс не покриває амбулаторні лабораторні дослідження";
            }
            _db.Preauths.Add(pre);
            foreach (var t in picked)
                _db.PreauthItems.Add(new LabPreauthItem { Id = Id($"preauth-item:{added}:{t.Code}"), PreauthId = id, TestId = t.Id, Code = t.Code, Name = t.Name, Amount = t.Price, IsApproved = r.Status == PreauthStatuses.Approved && approvedItems.Any(a => a.Id == t.Id) });
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ планшетні серії ПЛР/ІФА

    private async Task EnsureAssayTestAsync(string code, string name, string shortName, string unit)
    {
        if (await _db.Tests.AnyAsync(t => t.Code == code)) return;
        var section = await _db.Sections.AsNoTracking().Where(s => s.Code == "MICRO" || s.Code == "IMMUNO").Select(s => s.Id).FirstOrDefaultAsync()
                      ?? await _db.Sections.AsNoTracking().Select(s => s.Id).FirstAsync();
        var tube = await _db.TubeTypes.AsNoTracking().Select(t => (int?)t.Id).FirstOrDefaultAsync();
        var bio = await _db.BiomaterialTypes.AsNoTracking().Select(b => b.Id).FirstAsync();
        _db.Tests.Add(new LabTestDefinition
        {
            Code = code, Name = name, ShortName = shortName, ResultType = "TEXT", Category = "MICROBIOLOGY", Unit = unit, DecimalPlaces = 0, LabSectionId = section, TubeTypeId = tube, BiomaterialTypeId = bio,
            TurnaroundHours = 24, RequiresManualVerification = true, IsQcTracked = false, Price = 380, IsActive = true
        });
        await _db.SaveChangesAsync();
    }

    private async Task<int> SeedPlateAsync()
    {
        var plate = _services.GetRequiredService<PlateAssayService>();
        await EnsureAssayTestAsync("PCR_SARS2", "ПЛР: РНК вірусу SARS-CoV-2", "SARS-CoV-2", "");
        await EnsureAssayTestAsync("PCR_INFA", "ПЛР: РНК вірусу грипу A", "Грип A", "");
        await EnsureAssayTestAsync("PCR_HBV", "ПЛР: ДНК вірусу гепатиту B (кількісно)", "HBV ДНК", "МО/мл");
        await EnsureAssayTestAsync("ELISA_HBSAG", "ІФА: HBsAg", "HBsAg", "");
        if (!await _db.AssayProtocols.AnyAsync(p => p.Code == "PCR-RESP"))
            await plate.SaveProtocolAsync(null, new AssayProtocolRequest
            {
                Code = "PCR-RESP", Name = "Респіраторна панель (SARS-CoV-2, грип A)", Kind = "PCR", IcTarget = "IC", IcCtMin = 20, IcCtMax = 35,
                Targets = new List<PcrTarget> { new() { Target = "SARS2", TestCode = "PCR_SARS2", CtCutoff = 38 }, new() { Target = "INFA", TestCode = "PCR_INFA", CtCutoff = 38 } }
            });
        if (!await _db.AssayProtocols.AnyAsync(p => p.Code == "PCR-HBV"))
            await plate.SaveProtocolAsync(null, new AssayProtocolRequest
            {
                Code = "PCR-HBV", Name = "ДНК вірусу гепатиту B, кількісно", Kind = "PCR", IcTarget = "IC", IcCtMin = 22, IcCtMax = 34,
                Targets = new List<PcrTarget> { new() { Target = "HBV", TestCode = "PCR_HBV", CtCutoff = 40, Slope = -3.35, Intercept = 40.2, Loq = 20, Unit = "МО/мл" } }
            });
        if (!await _db.AssayProtocols.AnyAsync(p => p.Code == "ELISA-HBSAG"))
            await plate.SaveProtocolAsync(null, new AssayProtocolRequest
            {
                Code = "ELISA-HBSAG", Name = "HBsAg, ІФА (набір для скринінгу)", Kind = "ELISA", TestCode = "ELISA_HBSAG", CutoffFormula = "NC_MEAN_PLUS", CutoffK = 0.05, GreyLow = 0.9, GreyHigh = 1.1, NcMaxOd = 0.15, PcMinOd = 0.8, BlankSubtract = false
            });

        var barcodes = (await RecentSamplesAsync(200, 60)).Select(s => s.Barcode).ToList();
        if (barcodes.Count < 40) throw new InvalidOperationException("Недостатньо проб для планшетних серій");
        var rnd = new Random(20261203);
        static string Well(int i) => $"{(char)('A' + i / 12)}{i % 12 + 1}";
        static string F(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        string Pcr(int offset, int samples, bool failNc)
        {
            var sb = new StringBuilder("Well;Sample;Target;Ct\n");
            var i = 0;
            void Row(string name, double? sars, double? infa, double ic)
            {
                var w = Well(i++);
                sb.Append($"{w};{name};SARS2;{(sars.HasValue ? F(sars.Value) : "Undetermined")}\n{w};{name};INFA;{(infa.HasValue ? F(infa.Value) : "Undetermined")}\n{w};{name};IC;{F(ic)}\n");
            }
            Row("NC", failNc ? 36.1 : null, null, 28.4);
            Row("PC", 24.2, 25.1, 27.9);
            for (var s = 0; s < samples; s++)
                Row(barcodes[offset + s], s % 5 == 1 ? 21 + rnd.NextDouble() * 12 : null, s % 7 == 3 ? 24 + rnd.NextDouble() * 10 : null, 27 + rnd.NextDouble() * 3);
            return sb.ToString();
        }
        async Task Run(PlateRunRequest req, int daysAgo, int hour)
        {
            var dto = JsonSerializer.SerializeToElement(await plate.ImportAsync(req), WebJson);
            var id = dto.GetProperty("id").GetString()!;
            var run = await _db.PlateRuns.FirstAsync(r => r.Id == id);
            var at = DateTime.UtcNow.Date.AddDays(-daysAgo).AddHours(hour);
            run.ImportedAt = at; run.Number = $"{run.Kind}-{at:yyMMdd-HHmm}";
            await _db.SaveChangesAsync();
        }
        var made = 0;
        await Run(new PlateRunRequest { ProtocolCode = "PCR-RESP", FileName = "resp-panel-run1.csv", Content = Pcr(0, 14, false) }, 3, 9); made++;
        await Run(new PlateRunRequest { ProtocolCode = "PCR-RESP", FileName = "resp-panel-run2.csv", Content = Pcr(14, 12, false) }, 1, 8); made++;
        await Run(new PlateRunRequest { ProtocolCode = "PCR-RESP", FileName = "resp-panel-run3-nc-fail.csv", Content = Pcr(26, 8, true) }, 0, 7); made++;
        var hbv = new StringBuilder("Well;Sample;Target;Ct\n");
        var hi = 0;
        void HRow(string name, double? ct, double ic) { var w = Well(hi++); hbv.Append($"{w};{name};HBV;{(ct.HasValue ? F(ct.Value) : "Undetermined")}\n{w};{name};IC;{F(ic)}\n"); }
        HRow("NC", null, 28); HRow("PC", 26.0, 28);
        for (var s = 0; s < 6; s++) HRow(barcodes[34 + s], s == 2 ? null : 18 + s * 3.1, 27 + rnd.NextDouble() * 2);
        await Run(new PlateRunRequest { ProtocolCode = "PCR-HBV", FileName = "hbv-quant-run1.csv", Content = hbv.ToString() }, 2, 11); made++;
        string Elisa(bool badPc)
        {
            var ods = new Dictionary<string, double> { ["A1"] = 0.045, ["B1"] = 0.052, ["C1"] = 0.048, ["D1"] = badPc ? 0.35 : 1.62, ["E1"] = badPc ? 0.31 : 1.55 };
            for (var s = 0; s < 16; s++) ods[Well(5 + s)] = s % 6 == 2 ? 0.9 + rnd.NextDouble() * 0.9 : 0.04 + rnd.NextDouble() * 0.05;
            var sb = new StringBuilder();
            foreach (var kv in ods) sb.Append($"{kv.Key};{kv.Value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}\n");
            return sb.ToString();
        }
        List<PlateLayoutItem> Layout(int offset)
        {
            var l = new List<PlateLayoutItem> { new() { Well = "A1", Role = "BLANK" }, new() { Well = "B1", Role = "NC" }, new() { Well = "C1", Role = "NC" }, new() { Well = "D1", Role = "PC" }, new() { Well = "E1", Role = "PC" } };
            for (var s = 0; s < 16; s++) l.Add(new PlateLayoutItem { Well = Well(5 + s), Role = "SAMPLE", Barcode = barcodes[offset + s] });
            return l;
        }
        await Run(new PlateRunRequest { ProtocolCode = "ELISA-HBSAG", FileName = "hbsag-plate1.csv", Content = Elisa(false), Layout = Layout(40) }, 2, 14); made++;
        await Run(new PlateRunRequest { ProtocolCode = "ELISA-HBSAG", FileName = "hbsag-plate2.csv", Content = Elisa(true), Layout = Layout(40) }, 0, 10); made++;
        return made;
    }

    // ------------------------------------------------------------------ вхідні направлення МІС

    private async Task EnsureInterventionAsync(string code, string name, string profileCode)
    {
        var iv = await _db.Interventions.FirstOrDefaultAsync(i => i.Code == code);
        if (iv == null)
        {
            iv = new LabEhealthIntervention { Id = Id("intervention:" + code), Code = code, Name = name, IsActive = true };
            _db.Interventions.Add(iv);
        }
        var profile = await _db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.Code == profileCode);
        if (profile != null && !await _db.InterventionMaps.AnyAsync(m => m.InterventionId == iv.Id))
            _db.InterventionMaps.Add(new LabInterventionMap { Id = Id("intervention-map:" + code), InterventionId = iv.Id, ProfileId = profile.Id, IndicatorSelectionMode = SelectionModes.Fixed, Readiness = Readiness.Ready, IsActive = true });
        await _db.SaveChangesAsync();
    }

    private static readonly Dictionary<string, string[]> MisIndicators = new()
    {
        ["A34011"] = new[] { "WBC", "RBC", "HGB", "HCT", "PLT" }, ["A34012"] = new[] { "GLU", "CREAT", "UREA", "CRP" }, ["A34010"] = new[] { "K", "NA", "CL" },
        ["B34029"] = new[] { "PT", "INR", "APTT" }, ["A34020"] = new[] { "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE" }
    };

    private async Task<int> SeedMisReferralsAsync()
    {
        var mis = _services.GetRequiredService<MisReferralService>();
        var catalog = new (string Code, string Name, string Profile)[]
        {
            ("A34011", "Загальний аналіз крові з лейкоцитарною формулою", "CBC"), ("A34012", "Біохімічний аналіз крові", "BIO"), ("A34010", "Електроліти крові", "ELEC"),
            ("B34029", "Коагулограма", "COAG"), ("A34020", "Кислотно-лужний стан і гази крові", "ABG")
        };
        foreach (var c in catalog) await EnsureInterventionAsync(c.Code, c.Name, c.Profile);
        var usable = (await _db.InterventionMaps.AsNoTracking().Where(m => m.IsActive && m.ProfileId != null).Select(m => m.Intervention!.Code).ToListAsync()).ToHashSet();
        var patients = await RealPatientsAsync(40, 10);
        var codes = catalog.Select(c => c.Code).Where(usable.Contains).ToList();
        if (patients.Count < 8 || codes.Count < 2) throw new InvalidOperationException("Немає співставлених інтервенцій чи пацієнтів для направлень");
        var specs = new (string Dept, string Doctor, string Ctx, string? Source, string Priority, int[] Items, string? Partner)[]
        {
            ("Хірургічне відділення № 2", "Кравчук О. М.", ReferralContexts.Inpatient, null, "ROUTINE", new[] { 0, 1 }, null),
            ("Кардіологічне відділення", "Гринь В. А.", ReferralContexts.Inpatient, null, "ROUTINE", new[] { 0, 2, 3 }, null),
            ("Неврологічне відділення", "Пилипенко С. І.", ReferralContexts.Inpatient, null, "CITO", new[] { 0, 3 }, null),
            ("Консультативна поліклініка", "Мельник Н. І.", ReferralContexts.Ambulatory, null, "ROUTINE", new[] { 0, 1 }, null),
            ("Лікарня Харківського району", "Іваненко Л. П.", ReferralContexts.Ambulatory, ReferralSources.Partner, "ROUTINE", new[] { 1, 2 }, "Лікарня Харківського району"),
            ("Лікарня Чугуївського району", "Ковальчук Р. Д.", ReferralContexts.Ambulatory, ReferralSources.Partner, "ROUTINE", new[] { 0, 1, 3 }, "Лікарня Чугуївського району"),
            ("Терапевтичне відділення", "Бондар Т. С.", ReferralContexts.Inpatient, null, "ROUTINE", new[] { 0, 1, 2 }, null),
            ("Приватний медичний центр", "Рудь А. Ю.", ReferralContexts.Ambulatory, ReferralSources.Partner, "ROUTINE", new[] { 1 }, "Приватний медичний центр")
        };
        var added = 0;
        var idx = 0;
        foreach (var s in specs)
        {
            var misId = Id($"mis-referral:{idx}");
            idx++;
            if (await _db.Orders.AnyAsync(o => o.MisReferralId == misId)) { added++; continue; }
            try
            {
                await mis.CreateAsync(new MisReferralRequest
                {
                    MisReferralId = misId, ReferralNumber = $"НП-{DateTime.UtcNow:yyMM}-{1200 + idx * 13}", Context = s.Ctx, Source = s.Source, PatientId = patients[idx % patients.Count].Id, Department = s.Dept, DoctorName = s.Doctor,
                    Priority = s.Priority, PartnerName = s.Partner, ReceivedAt = DateTime.UtcNow.AddMinutes(s.Priority == "CITO" ? -3 : -(8 + idx * 17)),
                    Items = s.Items.Where(i => i < codes.Count).Select(i => new MisReferralItemRequest { InterventionCode = codes[i], Indicators = MisIndicators[codes[i]].ToList() }).ToList()
                });
                added++;
            }
            catch (Exception ex) { _log.LogWarning(ex, "ХОКЛ F3: направлення МІС не створено"); Failures.Add("mis#" + idx + ": " + ex.Message); _db.ChangeTracker.Clear(); await ActAsAsync("admin"); }
        }
        if (added < specs.Length) throw new InvalidOperationException("Створено направлень: " + added + "; " + string.Join(" | ", Failures.TakeLast(2)));
        return added;
    }
}

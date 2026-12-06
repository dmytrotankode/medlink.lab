using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>Наповнення демо-організації ХОКЛ для роликів: контроль якості, клініки-замовники, документи, лікарі й чергування.</summary>
[Collection("hokl")]
public class HoklDemoContentTests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklDemoContentTests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    // ------------------------------------------------------------------ контроль якості

    [Fact]
    public async Task Every_qc_analyzer_has_two_levels_with_six_to_eight_indicators_and_thirty_days_of_points()
    {
        var data = await _f.InHoklAsync(async (_, db) =>
        {
            var analyzers = await db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Code);
            var materials = await db.QcMaterials.AsNoTracking().Include(m => m.Targets).Where(m => analyzers.Keys.Contains(m.AnalyzerId)).ToListAsync();
            var first = await db.QcResults.AsNoTracking().MinAsync(r => (DateTime?)r.RunAt);
            var count = await db.QcResults.AsNoTracking().CountAsync();
            return (analyzers, materials, first, count);
        });
        foreach (var plan in HoklQualityData.Analyzers)
        {
            var mats = data.materials.Where(m => data.analyzers[m.AnalyzerId] == plan.AnalyzerCode).ToList();
            Assert.Equal(2, mats.Count);
            Assert.Contains(mats, m => m.Level == "LEVEL_1_LOW");
            Assert.Contains(mats, m => m.Level == "LEVEL_2_NORMAL");
            Assert.All(mats, m => Assert.InRange(m.Targets.Count, 6, 8));
        }
        Assert.True(data.first <= DateTime.UtcNow.AddDays(-28), "точки контролю за 30 діб");
        Assert.True(data.count > 5000);
    }

    [Fact]
    public async Task Planted_westgard_violations_cover_all_five_rules_with_lockouts_and_protocols()
    {
        var rules = await _f.InHoklAsync((_, db) => db.QcResults.AsNoTracking().Where(r => r.IsRejection).Select(r => r.ViolatedRulesJson).ToListAsync());
        foreach (var rule in new[] { "1_3s", "2_2s", "R_4s", "4_1s", "10_x" })
            Assert.Contains(rules, j => j.Contains($"\"{rule}\""));

        var lockouts = await _f.InHoklAsync((_, db) => db.Lockouts.AsNoTracking().ToListAsync());
        Assert.True(lockouts.Count(l => l.ResolvedAt != null) >= 5, "розблоковані з причиною");
        Assert.All(lockouts.Where(l => l.ResolvedAt != null), l =>
        {
            Assert.False(string.IsNullOrWhiteSpace(l.Cause));
            Assert.False(string.IsNullOrWhiteSpace(l.Action));
            Assert.False(string.IsNullOrWhiteSpace(l.ProtocolText));
            Assert.NotNull(l.ResolvedById);
        });
        var active = lockouts.Where(l => l.ResolvedAt == null).ToList();
        Assert.Contains(active, l => l.TestCode == "FT3");
        var capa = await _f.InHoklAsync((_, db) => db.Nonconformities.AsNoTracking().CountAsync(n => n.Source == NonconformitySources.QcLockout));
        Assert.True(capa >= 6, "кожне блокування має запис невідповідності");
    }

    [Fact]
    public async Task Levey_jennings_and_sigma_endpoints_return_charts_for_seeded_violations()
    {
        var head = await _f.HoklAsync("head");
        var (materialId, analyzerId) = await _f.InHoklAsync(async (_, db) =>
        {
            var m = await db.QcMaterials.AsNoTracking().Include(x => x.Analyzer).FirstAsync(x => x.Analyzer!.Code == "OKL-COBAS-C303" && x.Level == "LEVEL_2_NORMAL");
            return (m.Id, m.AnalyzerId);
        });
        var lj = await Json(await head.GetAsync($"{Base}/qc/levey-jennings?analyzerId={analyzerId}&materialId={materialId}&testCode=ALT&days=30"));
        var points = lj["points"]!.AsArray();
        Assert.True(points.Count >= 55);
        Assert.Contains(points, p => p!["rules"]!.AsArray().Any(r => r!.GetValue<string>() == "1_3s"));

        var sigma = await Json(await head.GetAsync($"{Base}/qc/sigma?analyzerId={analyzerId}"));
        var rows = sigma["rows"]!.AsArray();
        Assert.True(rows.Count(r => r!["sigma"] != null) >= 8, "σ розраховано за показниками приладу");
        Assert.Contains(rows, r => r!["chartX"] != null);
        Assert.Contains(rows, r => r!["sigma"] != null && r["sigma"]!.GetValue<double>() < 3); // слабка методика: кандидат на CAPA
    }

    [Fact]
    public async Task Eqa_has_programs_rounds_with_z_scores_peer_comparison_and_a_capa_for_the_unsatisfactory_result()
    {
        var rounds = await _f.InHoklAsync(async (_, db) => (
            programs: await db.EqaPrograms.AsNoTracking().CountAsync(),
            results: await db.EqaResults.AsNoTracking().Where(r => r.ZScore != null).ToListAsync(),
            rounds: await db.EqaRounds.AsNoTracking().Select(r => r.Status).ToListAsync()));
        Assert.True(rounds.programs >= 3);
        Assert.Contains(EqaRoundStatuses.Closed, rounds.rounds);
        Assert.Contains(EqaRoundStatuses.Evaluated, rounds.rounds);
        Assert.Contains(EqaRoundStatuses.Submitted, rounds.rounds);
        Assert.Contains(EqaRoundStatuses.Open, rounds.rounds);
        Assert.True(rounds.results.Count >= 100);
        Assert.All(rounds.results, r => { Assert.NotNull(r.PeerMean); Assert.NotNull(r.Participants); });
        Assert.Contains(rounds.results, r => r.Evaluation == "UNSATISFACTORY" && r.NonconformityId != null);
        Assert.Contains(rounds.results, r => r.Evaluation == "QUESTIONABLE");

        var head = await _f.HoklAsync("head");
        var list = await Json(await head.GetAsync($"{Base}/eqa/rounds"));
        Assert.True(list.AsArray().Count >= 10);
    }

    [Fact]
    public async Task Calibration_journal_has_accepted_rejected_expiring_and_expired_records()
    {
        var head = await _f.HoklAsync("head");
        var list = (await Json(await head.GetAsync($"{Base}/calibrations"))).AsArray();
        Assert.True(list.Count >= 25);
        var statuses = list.Select(c => c!["status"]?.GetValue<string>()).ToHashSet();
        Assert.True(statuses.Count >= 3, "різні стани: " + string.Join(",", statuses));
        Assert.Contains(list, c => c!["accepted"]!.GetValue<bool>() == false && !string.IsNullOrWhiteSpace(c["rejectReason"]?.GetValue<string>()));
    }

    // ------------------------------------------------------------------ клініки-замовники

    [Fact]
    public async Task Clients_have_types_commercial_clinics_with_own_price_and_share_in_history()
    {
        var payers = await _f.InHoklAsync((_, db) => db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic).ToListAsync());
        Assert.Contains(payers, p => p.ClinicType == ClinicTypes.DistrictHospital);
        Assert.True(payers.Count(p => p.ClinicType == ClinicTypes.Commercial) >= 3);
        Assert.Contains(payers, p => p.ClinicType == ClinicTypes.Other);
        Assert.Contains(payers, p => p.Name == "Клініка 1");
        Assert.Contains(payers, p => p.Name == "Клініка 2");
        Assert.All(payers, p => Assert.NotNull(p.ClinicType));

        var prices = await _f.InHoklAsync(async (_, db) =>
        {
            var district = await db.PriceLists.AsNoTracking().Include(l => l.Items).FirstAsync(l => l.Code == HoklDemoSeeder.DistrictPriceList);
            var commercial = await db.PriceLists.AsNoTracking().Include(l => l.Items).FirstAsync(l => l.Code == HoklData.CommercialPriceList);
            return (district: district.Items.Sum(i => i.Price), commercial: commercial.Items.Sum(i => i.Price), n: commercial.Items.Count);
        });
        Assert.True(prices.n > 5);
        Assert.True(prices.commercial > prices.district * 1.3m, "комерційний прайс вищий за договірний");

        var economist = await _f.HoklAsync("economist");
        var summary = await Json(await economist.GetAsync($"{Base}/analytics/districts?from={DateTime.UtcNow.AddDays(-60):yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}"));
        var items = summary["items"]!.AsArray();
        var commercialRows = items.Where(i => i!["clinicType"]!.GetValue<string>() == "COMMERCIAL").ToList();
        Assert.True(commercialRows.Count >= 3);
        Assert.Contains(commercialRows, i => i!["orders"]!.GetValue<int>() > 0 && i["amount"]!.GetValue<decimal>() > 0 && i["sharePct"]!.GetValue<double>() > 0);
        Assert.Contains(summary["byType"]!.AsArray(), t => t!["type"]!.GetValue<string>() == "DISTRICT_HOSPITAL");
        Assert.Contains(summary["byType"]!.AsArray(), t => t!["type"]!.GetValue<string>() == "COMMERCIAL");
    }

    [Fact]
    public async Task Clients_repair_moves_outpatient_orders_to_commercial_clinics_once()
    {
        var moved = await _f.InHoklAsync(async (sp, db) =>
        {
            var seeder = sp.GetRequiredService<HoklClientsSeeder>();
            Assert.Equal(0, await seeder.RepairHistoryAsync()); // уже є замовлення комерційних клінік
            var commercialIds = await db.Payers.Where(p => p.Code.StartsWith("CK-")).Select(p => p.Id).ToListAsync();
            var poly = HoklData.Departments.First(d => d.Code == "POLY").Name;
            var orders = await db.Orders.Where(o => o.PayerId != null && commercialIds.Contains(o.PayerId)).ToListAsync();
            foreach (var o in orders) { o.PayerId = null; o.RequestingDepartmentName = poly; o.ReferralType = ReferralTypes.Internal; }
            await db.SaveChangesAsync();
            var n = await seeder.RepairHistoryAsync();
            Assert.Equal(0, await seeder.RepairHistoryAsync());
            return (n, was: orders.Count);
        });
        Assert.True(moved.n > 0 || moved.was == 0);
    }

    // ------------------------------------------------------------------ документи

    [Fact]
    public async Task Laboratory_requisites_carry_a_neutral_logo_and_fictional_details()
    {
        var req = await _f.InHoklAsync((_, db) => db.Requisites.AsNoTracking().FirstAsync());
        Assert.StartsWith("data:image/svg+xml;base64,", req.LogoUrl);
        Assert.Equal(HoklData.Edrpou, req.Edrpou);
        Assert.False(string.IsNullOrWhiteSpace(req.LicenseNumber));
        Assert.False(string.IsNullOrWhiteSpace(req.Phone));
        Assert.NotEqual(HoklData.OldEdrpou, req.Edrpou);
    }

    [Fact]
    public async Task Conclusion_templates_and_handover_acts_are_seeded_and_pdf_has_the_branded_layout()
    {
        var doctor = await _f.HoklAsync("doctor1");
        var templates = (await Json(await doctor.GetAsync($"{Base}/conclusion-templates"))).AsArray();
        Assert.InRange(templates.Count, 6, 8);

        var acts = await _f.InHoklAsync((_, db) => db.ReportHandoverActs.AsNoTracking().ToListAsync());
        Assert.NotEmpty(acts);
        Assert.All(acts, a => { Assert.NotNull(a.Pdf); Assert.True(a.OrdersCount > 0); });

        var orderId = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Where(o => o.Status == OrderStatuses.Released).Select(o => o.Id).FirstAsync());
        var pdf = await doctor.GetAsync($"{Base}/orders/{orderId}/report.pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes[..4]));
        Assert.True(bytes.Length > 8_000);
    }

    // ------------------------------------------------------------------ лікарі й чергування

    [Fact]
    public async Task Doctors_have_department_flag_phone_and_a_duty_schedule_with_a_doctor_on_duty_now()
    {
        var doctors = await _f.InHoklAsync((_, db) => db.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings).Where(e => e.LabSettings!.IsDoctor).ToListAsync());
        Assert.True(doctors.Count >= HoklDutySeeder.Doctors.Length + HoklDutySeeder.LabDoctors.Length - 1);
        Assert.All(doctors, d => { Assert.NotNull(d.DepartmentId); Assert.False(string.IsNullOrWhiteSpace(d.Person?.Phone)); });

        var now = DateTime.UtcNow;
        var onDuty = await _f.InHoklAsync(async (_, db) => await db.DutyShifts.AsNoTracking().Where(s => s.StartsAt <= now && s.EndsAt > now).Select(s => s.DepartmentId).Distinct().ToListAsync());
        var emd = DeterministicGuid.For("hokl:division:EMD");
        Assert.Contains(emd, onDuty);
        Assert.True(onDuty.Count >= 10);
        var range = await _f.InHoklAsync((_, db) => db.DutyShifts.AsNoTracking().Select(s => new { s.StartsAt }).ToListAsync());
        Assert.True(range.Min(r => r.StartsAt) < now.AddDays(-5) && range.Max(r => r.StartsAt) > now.AddDays(10));
    }

    // ------------------------------------------------------------------ профіль налаштувань HOKL_TRANSITION

    [Fact]
    public async Task Hokl_settings_follow_transition_profile_once_and_keep_later_admin_changes()
    {
        var s = await _f.InHoklAsync(async (_, db) =>
        {
            var marked = await db.SeedMarkers.AsNoTracking().AnyAsync(m => m.Code == MedLink.LIS.Api.Data.Seed.SeedService.MarkerCode(HoklDemoSeeder.SettingsProfileMarker));
            return (marked, settings: await db.Settings.AsNoTracking().FirstAsync());
        });
        Assert.True(s.marked);
        Assert.Equal("HOKL_TRANSITION", s.settings.ClinicProfile);
        Assert.Equal(30, s.settings.CriticalEscalationMinutes);
        Assert.Equal("WARN", s.settings.QcEnforcementMode);
        Assert.False(s.settings.QcRerouteOnFail);
        Assert.True(s.settings.ReceiveAllowsUncollected);
        Assert.Equal("AFTER_WITHIN_N", s.settings.CriticalNotifyMode);
        Assert.Equal("PRECHECK", s.settings.AutoverifyMode);

        // адміністратор змінив строк — повторний прохід сідера (рестарт, повторне засівання) його не перезаписує
        var head = await _f.HoklAsync("admin");
        try
        {
            await Json(await head.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationMinutes = 45 }));
            var applied = await _f.InHoklAsync((sp, _) => sp.GetRequiredService<HoklDemoSeeder>().EnsureTransitionProfileAsync());
            Assert.Equal(0, applied);
            Assert.Equal(45, (await Json(await head.GetAsync($"{Base}/settings/lab")))["criticalEscalationMinutes"]!.GetValue<int>());
        }
        finally { await head.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationMinutes = 30 }); }
    }

    // ------------------------------------------------------------------ ідемпотентність

    [Fact]
    public async Task Reseeding_adds_nothing()
    {
        var again = await _f.InHoklAsync(async (sp, db) =>
        {
            var quality = await sp.GetRequiredService<HoklQualitySeeder>().SeedAsync();
            var duty = await sp.GetRequiredService<HoklDutySeeder>().SeedAsync();
            var docs = await sp.GetRequiredService<HoklDocumentsSeeder>().SeedAsync();
            await sp.GetRequiredService<HoklClientsSeeder>().EnsureClientsAsync();
            return (quality, duty, docs, payers: await db.Payers.CountAsync(p => p.Kind == PayerKinds.Clinic));
        });
        Assert.Equal(0, again.quality);
        Assert.Equal(0, again.duty);
        Assert.Equal(0, again.docs);
        Assert.Equal(HoklData.AllClients.Length, again.payers - await _f.InHoklAsync((_, db) => db.Payers.CountAsync(p => p.Kind == PayerKinds.Clinic && !p.Code.StartsWith("RL-") && !p.Code.StartsWith("CK-"))));
    }
}

// =============================================================================
// Клініки-замовники демо-організації ХОКЛ (маркер hokl.clients): тип клініки (районна лікарня / комерційна клініка / інший заклад),
// комерційні клініки з власним прайсом і договорами, частка замовлень і суми в історії. Ідемпотентний: на базі стенду,
// де історія вже створена, частину амбулаторних направлень переносить на комерційні клініки (без видалення замовлень).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklClientsSeeder
{
    public const string Marker = "hokl.clients";
    private const double RepairShare = 0.45;

    private readonly LisDbContext _db;
    public HoklClientsSeeder(LisDbContext db) => _db = db;

    /// <summary>Стабільний (не залежить від процесу) хеш рядка для детермінованого вибору.</summary>
    private static int Stable(string s) { unchecked { var h = 17; foreach (var c in s) h = h * 31 + c; return Math.Abs(h % 100000); } }

    /// <summary>Комерційний прайс, платники-клініки й типи клінік (до створення історії).</summary>
    public async Task EnsureClientsAsync()
    {
        var list = await _db.PriceLists.Include(l => l.Items).FirstOrDefaultAsync(l => l.Code == HoklData.CommercialPriceList);
        if (list == null)
        {
            list = new LabPriceList { Code = HoklData.CommercialPriceList, Name = "Комерційний прайс для клінік-замовників", ValidFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true };
            var profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
            var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
            foreach (var p in HoklData.Panels)
            {
                var price = HoklData.ClientPrice(p.Price, "CK-");
                if (p.ProfileCode != null && profiles.TryGetValue(p.ProfileCode, out var pid)) list.Items.Add(new LabPriceListItem { PriceListId = list.Id, ProfileId = pid, Price = price });
                else if (p.Tests.Length == 1 && tests.TryGetValue(p.Tests[0], out var tid)) list.Items.Add(new LabPriceListItem { PriceListId = list.Id, TestId = tid, Price = price });
            }
            _db.PriceLists.Add(list);
            await _db.SaveChangesAsync();
        }
        var codes = await _db.Payers.ToDictionaryAsync(p => p.Code);
        foreach (var d in HoklData.CommercialClinics)
        {
            if (codes.ContainsKey(d.Code)) continue;
            _db.Payers.Add(new LabPayer
            {
                Id = DeterministicGuid.For("hokl:payer:" + d.Code), Code = d.Code, Name = d.Organization, Kind = PayerKinds.Clinic, ClinicType = HoklData.ClinicTypeOf(d.Code), OrganizationName = d.Organization,
                ContractNumber = d.Contract, ContractDate = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc), ContractValidTo = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
                PriceListId = list.Id, CoveragePct = 100, IsActive = true, ContactPerson = "Адміністратор клініки", Phone = "+380 57 " + (700 + Stable(d.Code) % 99).ToString("000") + "-00-" + (10 + Stable(d.Code + "x") % 89)
            });
        }
        foreach (var p in codes.Values.Where(p => p.Kind == PayerKinds.Clinic && p.ClinicType == null)) p.ClinicType = HoklData.IsClient(p.Code) ? HoklData.ClinicTypeOf(p.Code) : ClinicTypes.Other;
        await _db.SaveChangesAsync();
    }

    /// <summary>На базі зі створеною історією: частину амбулаторних направлень консультативної поліклініки відносить до комерційних клінік (з комерційним прайсом).</summary>
    public async Task<int> RepairHistoryAsync()
    {
        var commercial = await _db.Payers.AsNoTracking().Where(p => p.Code.StartsWith("CK-")).ToListAsync();
        if (commercial.Count == 0 || await _db.Orders.AnyAsync(o => o.PayerId != null && commercial.Select(c => c.Id).Contains(o.PayerId))) return 0;
        var poly = HoklData.Departments.First(d => d.Code == "POLY").Name;
        var reception = await _db.Divisions.AsNoTracking().Where(d => d.Code == HoklData.Reception).Select(d => d.Id).FirstOrDefaultAsync();
        var priceList = await _db.PriceLists.AsNoTracking().Include(l => l.Items).FirstAsync(l => l.Code == HoklData.CommercialPriceList);
        var byProfile = priceList.Items.Where(i => i.ProfileId != null).ToDictionary(i => i.ProfileId!, i => i.Price);
        var byTest = priceList.Items.Where(i => i.TestId != null).ToDictionary(i => i.TestId!, i => i.Price);
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Price);

        // на повному обсязі кандидатів тисячі: спершу лише ідентифікатори (у порядку часу), сутності — пакетами з очищенням трекера
        var candidateIds = await _db.Orders.AsNoTracking()
            .Where(o => o.PayerId == null && o.RequestingDepartmentName == poly && o.Status != OrderStatuses.Cancelled).OrderBy(o => o.OrderDatetime).Select(o => o.Id).ToListAsync();
        var weights = commercial.Select(c => HoklData.CommercialClinics.First(x => x.Code == c.Code).Weight).ToArray();
        var total = weights.Sum();
        var moved = 0;
        var selected = candidateIds.Select((id, i) => (Id: id, Index: i)).Where(x => Stable("hokl:clients:" + x.Id) % 1000 < RepairShare * 1000).ToList();
        foreach (var chunk in selected.Chunk(200))
        {
            var chunkIds = chunk.Select(x => x.Id).ToList();
            var loaded = (await _db.Orders.Include(o => o.Tests).Include(o => o.Charges).Where(o => chunkIds.Contains(o.Id)).ToListAsync()).ToDictionary(o => o.Id);
            foreach (var (id, i) in chunk)
            {
                if (!loaded.TryGetValue(id, out var o)) continue;
                MoveToClinic(o, i);
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
        return moved;

        void MoveToClinic(LabOrder o, int i)
        {
            var pick = Stable("hokl:clients:payer:" + o.Id) % 1000 / 1000.0 * total;
            var k = 0; var acc = weights[0];
            while (pick > acc && k < weights.Length - 1) acc += weights[++k];
            var payer = commercial[k];
            var charges = new List<LabOrderCharge>();
            foreach (var group in o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).GroupBy(t => t.ProfileId ?? t.TestId))
            {
                var first = group.First();
                decimal price;
                string code, name;
                if (first.ProfileId != null && byProfile.TryGetValue(first.ProfileId, out var pp)) { price = pp; code = first.ProfileId; name = HoklData.Panels.FirstOrDefault(p => p.Tests.Contains(first.TestCode))?.Name ?? first.TestName; }
                else if (byTest.TryGetValue(first.TestId, out var tp)) { price = tp; code = first.TestCode; name = first.TestName; }
                else { price = HoklData.ClientPrice(tests.GetValueOrDefault(first.TestId), payer.Code); code = first.TestCode; name = first.TestName; }
                if (first.ProfileId != null) { code = HoklData.Panels.FirstOrDefault(p => p.ProfileCode != null && p.Tests.Contains(first.TestCode))?.ProfileCode ?? first.TestCode; }
                charges.Add(new LabOrderCharge
                {
                    OrderId = o.Id, ProfileId = first.ProfileId, TestId = first.ProfileId == null ? first.TestId : null, Code = code, Name = name, PayerId = payer.Id, PayerKind = PayerKinds.Clinic,
                    PriceListId = priceList.Id, Amount = price, PayerAmount = price, CreatedOn = o.OrderDatetime
                });
            }
            if (charges.Count == 0) return;
            foreach (var c in o.Charges.ToList()) _db.OrderCharges.Remove(c);
            foreach (var c in charges) _db.OrderCharges.Add(c);
            o.PayerId = payer.Id; o.ReferralType = ReferralTypes.ExternalClinic; o.ReferrerOrganizationName = payer.OrganizationName; o.ReferrerNumber = $"{payer.Code[3..]}-{1000 + i % 9000}";
            o.ReferrerDoctorName = "Лікар клініки-замовника"; o.RequestingDepartmentName = null; if (reception != null) o.DepartmentId = reception;
            o.TotalPrice = charges.Sum(c => c.Amount); o.PayerAmount = o.TotalPrice; o.PatientAmount = 0;
            moved++;
        }
    }
}

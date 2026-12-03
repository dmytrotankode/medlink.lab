// =============================================================================
// Видалення транзакційних даних одного тенанта для скидання демо-організації: кореневі таблиці (напр. lab_order, ord_patient)
// і всі таблиці, що на них посилаються зовнішніми ключами (транзитивно), за даними каталогу PostgreSQL.
// Рядки видаляються лише з фільтром tenant_id поточного тенанта; дочірні таблиці — першими; самопосилання обнуляються.
// =============================================================================
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public static class TenantPurge
{
    public sealed class FkRow
    {
        public string Child { get; set; } = "";
        public string ChildColumn { get; set; } = "";
        public string Parent { get; set; } = "";
        public bool Nullable { get; set; }
    }

    private const string FkSql = @"
SELECT c.relname AS ""Child"", a.attname AS ""ChildColumn"", p.relname AS ""Parent"", NOT a.attnotnull AS ""Nullable""
FROM pg_constraint k
JOIN pg_class c ON c.oid = k.conrelid
JOIN pg_class p ON p.oid = k.confrelid
JOIN pg_namespace n ON n.oid = c.relnamespace
JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = k.conkey[1]
WHERE k.contype = 'f' AND n.nspname = current_schema()";

    private const string TenantColumnSql = @"
SELECT table_name AS ""Value"" FROM information_schema.columns WHERE table_schema = current_schema() AND column_name = 'tenant_id'";

    private static string Q(string ident) => "\"" + ident.Replace("\"", "\"\"") + "\"";

    /// <summary>Повертає порядок видалення (дочірні першими) для коренів і їхніх залежних таблиць.</summary>
    public static async Task<List<string>> PlanAsync(LisDbContext db, IEnumerable<string> roots)
    {
        var fks = await db.Database.SqlQueryRaw<FkRow>(FkSql).ToListAsync();
        var children = fks.Where(f => f.Child != f.Parent).GroupBy(f => f.Parent).ToDictionary(g => g.Key, g => g.Select(f => f.Child).Distinct().ToList());
        var order = new List<string>();
        var visiting = new HashSet<string>();
        var done = new HashSet<string>();
        void Visit(string t)
        {
            if (done.Contains(t) || !visiting.Add(t)) return;
            foreach (var ch in children.GetValueOrDefault(t) ?? new List<string>()) Visit(ch);
            visiting.Remove(t);
            done.Add(t);
            order.Add(t);
        }
        foreach (var r in roots) Visit(r);
        return order;
    }

    /// <summary>
    /// Видаляє рядки кореневої таблиці за переліком id і всі рядки, що на них посилаються (рекурсивно, за зовнішніми ключами PostgreSQL), лише в межах поточного тенанта.
    /// Інші дані тенанта не зачіпаються. Повертає кількість видалених рядків за таблицями.
    /// </summary>
    public static async Task<Dictionary<string, int>> DeleteRowsAsync(LisDbContext db, string rootTable, IReadOnlyCollection<string> ids)
    {
        var counts = new Dictionary<string, int>();
        if (ids.Count == 0) return counts;
        if (ids.Any(i => !Guid.TryParse(i, out _))) throw new ArgumentException("Очікуються GUID-ідентифікатори", nameof(ids));
        var tenant = db.CurrentTenantId;
        if (string.IsNullOrEmpty(tenant)) throw new InvalidOperationException("Тенант не визначено");
        var withTenant = (await db.Database.SqlQueryRaw<string>(TenantColumnSql).ToListAsync()).ToHashSet();
        var fks = await db.Database.SqlQueryRaw<FkRow>(FkSql).ToListAsync();
        db.Database.SetCommandTimeout(600);

        async Task Rec(string table, string cond, List<string> path)
        {
            foreach (var fk in fks.Where(f => f.Parent == table && f.Child != table && !path.Contains(f.Child)))
                await Rec(fk.Child, $"{Q(fk.ChildColumn)} IN (SELECT id FROM {Q(table)} WHERE {cond})", path.Append(table).ToList());
            foreach (var fk in fks.Where(f => f.Parent == table && f.Child == table && f.Nullable))
                await db.Database.ExecuteSqlRawAsync($"UPDATE {Q(table)} SET {Q(fk.ChildColumn)} = NULL WHERE {Q(fk.ChildColumn)} IN (SELECT id FROM {Q(table)} WHERE {cond})");
            var sql = withTenant.Contains(table)
                ? $"DELETE FROM {Q(table)} WHERE ({cond}) AND tenant_id::text = {{0}}"
                : $"DELETE FROM {Q(table)} WHERE {cond}";
            var n = await db.Database.ExecuteSqlRawAsync(sql, tenant);
            if (n > 0) counts[table] = counts.GetValueOrDefault(table) + n;
        }
        await Rec(rootTable, $"id IN ({string.Join(",", ids.Select(i => "'" + i + "'"))})", new List<string>());
        return counts;
    }

    public static async Task<Dictionary<string, int>> DeleteDependentsAsync(LisDbContext db, IEnumerable<string> roots, IEnumerable<string> extraTables)
    {
        var tenant = db.CurrentTenantId;
        if (string.IsNullOrEmpty(tenant)) throw new InvalidOperationException("Тенант не визначено");
        var withTenant = (await db.Database.SqlQueryRaw<string>(TenantColumnSql).ToListAsync()).ToHashSet();
        var fks = await db.Database.SqlQueryRaw<FkRow>(FkSql).ToListAsync();
        var plan = await PlanAsync(db, roots);
        var extra = extraTables.Where(withTenant.Contains).Where(t => !plan.Contains(t)).ToList();
        var counts = new Dictionary<string, int>();
        db.Database.SetCommandTimeout(600);

        // Таблиці з ключами, що посилаються на рядки з плану, але самі в план не входять (циклічні або без tenant_id), обробляються обнуленням.
        foreach (var t in plan.Where(withTenant.Contains))
            foreach (var fk in fks.Where(f => f.Child == t && f.Parent == t && f.Nullable))
                await db.Database.ExecuteSqlRawAsync($"UPDATE {Q(t)} SET {Q(fk.ChildColumn)} = NULL WHERE tenant_id::text = {{0}} AND {Q(fk.ChildColumn)} IS NOT NULL", tenant);

        foreach (var t in extra.Concat(plan))
        {
            if (withTenant.Contains(t))
                counts[t] = await db.Database.ExecuteSqlRawAsync($"DELETE FROM {Q(t)} WHERE tenant_id::text = {{0}}", tenant);
            else
            {
                // таблиця без tenant_id: видаляємо рядки, що посилаються на рядки тенанта в батьківській таблиці
                var n = 0;
                foreach (var fk in fks.Where(f => f.Child == t && withTenant.Contains(f.Parent)))
                    n += await db.Database.ExecuteSqlRawAsync($"DELETE FROM {Q(t)} WHERE {Q(fk.ChildColumn)} IN (SELECT id FROM {Q(fk.Parent)} WHERE tenant_id::text = {{0}})", tenant);
                counts[t] = n;
            }
        }
        return counts;
    }
}

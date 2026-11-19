using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class GuideTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public GuideTenantIsolationTests(LisApiFactory f) => _f = f;

    private static readonly string[] Tables =
    {
        "gd_app", "gd_folder", "gd_set", "gd_set_item", "gd_anchor", "gd_scenario",
        "gd_scenario_variable", "gd_step", "gd_scenario_version", "gd_media", "gd_progress", "gd_anchor_report"
    };

    private static readonly Dictionary<string, string[]> Ids = new()
    {
        ["gd_app"] = new[] { "0c6e0100-0000-4000-8000-000000000001", "0c6e0100-0000-4000-8000-000000000002", "0c6e0100-0000-4000-8000-000000000003" },
        ["gd_folder"] = new[] { "0c6e0200-0000-4000-8000-000000000001", "0c6e0200-0000-4000-8000-000000000002", "0c6e0200-0000-4000-8000-000000000003" },
        ["gd_set"] = new[] { "0c6e0300-0000-4000-8000-000000000001", "0c6e0300-0000-4000-8000-000000000002", "0c6e0300-0000-4000-8000-000000000003" },
        ["gd_set_item"] = new[] { "0c6e0400-0000-4000-8000-000000000001", "0c6e0400-0000-4000-8000-000000000002", "0c6e0400-0000-4000-8000-000000000003" },
        ["gd_anchor"] = new[] { "0c6e0500-0000-4000-8000-000000000001", "0c6e0500-0000-4000-8000-000000000002", "0c6e0500-0000-4000-8000-000000000003" },
        ["gd_scenario"] = new[] { "0c6e0600-0000-4000-8000-000000000001", "0c6e0600-0000-4000-8000-000000000002", "0c6e0600-0000-4000-8000-000000000003" },
        ["gd_scenario_variable"] = new[] { "0c6e0700-0000-4000-8000-000000000001", "0c6e0700-0000-4000-8000-000000000002", "0c6e0700-0000-4000-8000-000000000003" },
        ["gd_step"] = new[] { "0c6e0800-0000-4000-8000-000000000001", "0c6e0800-0000-4000-8000-000000000002", "0c6e0800-0000-4000-8000-000000000003" },
        ["gd_scenario_version"] = new[] { "0c6e0900-0000-4000-8000-000000000001", "0c6e0900-0000-4000-8000-000000000002", "0c6e0900-0000-4000-8000-000000000003" },
        ["gd_media"] = new[] { "0c6e0a00-0000-4000-8000-000000000001", "0c6e0a00-0000-4000-8000-000000000002", "0c6e0a00-0000-4000-8000-000000000003" },
        ["gd_progress"] = new[] { "0c6e0b00-0000-4000-8000-000000000001", "0c6e0b00-0000-4000-8000-000000000002", "0c6e0b00-0000-4000-8000-000000000003" },
        ["gd_anchor_report"] = new[] { "0c6e0c00-0000-4000-8000-000000000001", "0c6e0c00-0000-4000-8000-000000000002", "0c6e0c00-0000-4000-8000-000000000003" }
    };

    private static readonly TestTenantValues TenantFirst = new(
        "0a6e0000-0000-4000-8000-000000000001", "Лабораторія з інструкціями А", "0d6e0000-0000-4000-8000-000000000001", "м. Київ, вул. Довідкова, 1", "+380441000093",
        "0e6e0000-0000-4000-8000-000000000001", "test-user-guide-tenant-a", "0f6e0000-0000-4000-8000-000000000001", "Довідкова", "Ірина", "Петрівна",
        new DateTime(1985, 4, 12, 0, 0, 0, DateTimeKind.Utc), "F", "3100000093", "+380501000093", "guide-a@example.com", "м. Київ", "Адміністраторка інструкцій тенанта А",
        new DateTime(2022, 2, 1, 0, 0, 0, DateTimeKind.Utc), "Завідувачка лабораторії", "CERT-GUIDE-A-0001", new Guid("0c6e0000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a6e0000-0000-4000-8000-000000000002", "Лабораторія з інструкціями Б", "0d6e0000-0000-4000-8000-000000000002", "м. Львів, вул. Довідкова, 2", "+380322000094",
        "0e6e0000-0000-4000-8000-000000000002", "test-user-guide-tenant-b", "0f6e0000-0000-4000-8000-000000000002", "Довідковий", "Олег", "Іванович",
        new DateTime(1981, 10, 3, 0, 0, 0, DateTimeKind.Utc), "M", "3100000094", "+380501000094", "guide-b@example.com", "м. Львів", "Адміністратор інструкцій тенанта Б",
        new DateTime(2019, 6, 17, 0, 0, 0, DateTimeKind.Utc), "Завідувач лабораторії", "CERT-GUIDE-B-0002", new Guid("0c6e0000-0000-4000-8000-000000000002"));

    private sealed record GuideRows(string Number, string Label, string AuthorId, string CreatedOn, string ModifiedOn);

    private static readonly GuideRows RowsFirst = new("1", "тенант А", "0e6e0000-0000-4000-8000-000000000001", "2026-11-19 09:00:00", "2026-11-19 10:00:00");
    private static readonly GuideRows RowsSecond = new("2", "тенант Б", "0e6e0000-0000-4000-8000-000000000002", "2026-11-19 11:00:00", "2026-11-19 12:00:00");
    private static readonly GuideRows RowsShared = new("3", "спільний", "0e6e0000-0000-4000-8000-000000000003", "2026-11-19 07:00:00", "2026-11-19 08:00:00");

    private static string Id(string table, string number) => Ids[table][int.Parse(number) - 1];

    private static string InsertSql(GuideRows r, string tenant)
    {
        string n = r.Number, l = r.Label, e = r.AuthorId, c = r.CreatedOn, m = r.ModifiedOn;
        string app = Id("gd_app", n), media = Id("gd_media", n), folder = Id("gd_folder", n), set = Id("gd_set", n), anchor = Id("gd_anchor", n),
            scenario = Id("gd_scenario", n), setItem = Id("gd_set_item", n), variable = Id("gd_scenario_variable", n), step = Id("gd_step", n),
            version = Id("gd_scenario_version", n), progress = Id("gd_progress", n), report = Id("gd_anchor_report", n), sharedFolder = Id("gd_folder", RowsShared.Number);
        return $$"""
            INSERT INTO guide.gd_app (id, code, caption, base_url, default_locale, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{app}}', 'lab-guide-{{n}}', 'Лабораторія, {{l}}', 'http://localhost:5055/guide/{{n}}', 'uk', '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_media (id, app_id, kind, mime, file_name, size_bytes, content, transcript, duration_ms, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{media}}', '{{app}}', 'audio', 'audio/mpeg', 'narration-{{n}}.mp3', 3, decode('01020{{n}}', 'hex'), 'Надиктовка кроку, {{l}}', 1500, '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_folder (id, app_id, parent_id, code, caption, description, icon, sort_order, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{folder}}', '{{app}}', '{{sharedFolder}}', 'orders-{{n}}', 'Замовлення, {{l}}', 'Інструкції з оформлення замовлень, {{l}}', 'assignment', {{n}}, '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_set (id, app_id, code, caption, description, color, icon, sort_order, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{set}}', '{{app}}', 'start-{{n}}', 'Початок роботи, {{l}}', 'Перші кроки в лабораторії, {{l}}', '#1976d2', 'school', {{n}}, '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_anchor (id, app_id, code, caption, route_pattern, strategies, fingerprint, parent_levels, screenshot_id, health_status, health_checked_on, last_found_how, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{anchor}}', '{{app}}', 'orders-create-{{n}}', 'Кнопка створення замовлення, {{l}}', '/laboratory/orders', '[{"type":"testid","value":"orders-create-{{n}}","weight":1}]', '{"tag":"button","text":"Створити"}', 1, '{{media}}', 'ok', '{{c}}', 'testid', '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_scenario (id, app_id, folder_id, code, caption, description, icon, status, start_route, required_roles, required_module, tags, est_minutes, locale, sort_order, draft_version, published_version, published_on, published_by, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{scenario}}', '{{app}}', '{{folder}}', 'create-order-{{n}}', 'Створення замовлення, {{l}}', 'Покрокова інструкція створення замовлення, {{l}}', 'add_circle', 'published', '/laboratory/orders', '["LAB_ADMIN"]', 'qc', '["замовлення"]', 5, 'uk', {{n}}, 2, 1, '{{m}}', '{{e}}', '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_set_item (id, set_id, scenario_id, sort_order, tenant_id)
            VALUES ('{{setItem}}', '{{set}}', '{{scenario}}', {{n}}, {{tenant}});
            INSERT INTO guide.gd_scenario_variable (id, scenario_id, name, caption, kind, default_value, options, sort_order, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{variable}}', '{{scenario}}', 'patient_{{n}}', 'Пацієнт, {{l}}', 'fixed', 'Тестовий пацієнт {{n}}', '{"prefix":"TEST-","length":6}', {{n}}, '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_step (id, scenario_id, anchor_id, sort_order, step_type, title, body, route, highlight, parent_levels, rect, padding, placement, input_value, input_mode, expect, wait_route, timeout_ms, optional, block_outside, narration_media_id, transcript, created_by, created_on, modified_by, modified_on, record_state, tenant_id)
            VALUES ('{{step}}', '{{scenario}}', '{{anchor}}', {{n}}, 'click', 'Натисніть «Створити», {{l}}', 'Відкрийте форму нового замовлення, {{l}}', '/laboratory/orders', 'element', 0, '{"x":0.1,"y":0.2,"w":0.3,"h":0.1}', 6, 'bottom', 'Тестовий пацієнт {{n}}', 'show', 'click', '/laboratory/orders/new', 8000, false, true, '{{media}}', 'Натисніть кнопку створення замовлення, {{l}}', '{{e}}', '{{c}}', '{{e}}', '{{m}}', 2, {{tenant}});
            INSERT INTO guide.gd_scenario_version (id, scenario_id, version_no, snapshot, note, published_by, published_on, tenant_id)
            VALUES ('{{version}}', '{{scenario}}', 1, '{"steps":1}', 'Перша публікація, {{l}}', '{{e}}', '{{m}}', {{tenant}});
            INSERT INTO guide.gd_progress (id, scenario_id, version_no, employee_id, status, last_step, started_on, completed_on, mode, tenant_id)
            VALUES ('{{progress}}', '{{scenario}}', 1, '{{e}}', 'completed', 1, '{{c}}', '{{m}}', 'guided', {{tenant}});
            INSERT INTO guide.gd_anchor_report (id, anchor_id, scenario_id, step_id, outcome, how, confidence, route, new_strategies, new_fingerprint, employee_id, reported_on, resolved, tenant_id)
            VALUES ('{{report}}', '{{anchor}}', '{{scenario}}', '{{step}}', 'healed', 'text', 0.875, '/laboratory/orders', '[{"type":"text","value":"Створити","weight":0.8}]', '{"tag":"button","text":"Створити"}', '{{e}}', '{{m}}', true, {{tenant}});
            """;
    }

    private static List<string> Expected(GuideRows own) =>
        Tables.Select(t => t + ": " + string.Join(" | ", new[] { Id(t, own.Number), Id(t, RowsShared.Number) }.OrderBy(v => v, StringComparer.Ordinal))).ToList();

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

    private static async Task<List<string>> ReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId)
    {
        var lines = new List<string>();
        foreach (var table in Tables)
            lines.Add(table + ": " + string.Join(" | ", (await InTenantAsync(connection, tenantId, $"SELECT id::text FROM guide.{table}")).OrderBy(v => v, StringComparer.Ordinal)));
        return lines;
    }

    [Fact]
    public async Task Guide_rows_of_one_tenant_are_hidden_from_the_other_and_rows_without_a_tenant_are_shown_to_both()
    {
        var pair = await _f.CreateTenantPairAsync(TenantFirst, TenantSecond);
        await using (var owner = new NpgsqlConnection(_f.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var insert = new NpgsqlCommand(InsertSql(RowsShared, "NULL") + InsertSql(RowsFirst, $"'{pair.First.TenantId}'") + InsertSql(RowsSecond, $"'{pair.Second.TenantId}'"), owner);
            await insert.ExecuteNonQueryAsync();
            var both = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand($"INSERT INTO guide.gd_set_item (id, set_id, scenario_id, folder_id, sort_order, tenant_id) VALUES ('0c6e0400-0000-4000-8000-000000000004', '{Id("gd_set", "1")}', '{Id("gd_scenario", "1")}', '{Id("gd_folder", "1")}', 4, '{pair.First.TenantId}')", owner);
                await command.ExecuteNonQueryAsync();
            });
            Assert.Equal("ck_gd_set_item_one", both.ConstraintName);
        }

        await using var connection = new NpgsqlConnection(_f.AppConnectionString);
        await connection.OpenAsync();
        Assert.Equal(Expected(RowsFirst), await ReadThroughRowLevelSecurityAsync(connection, pair.First.TenantId));
        Assert.Equal(Expected(RowsSecond), await ReadThroughRowLevelSecurityAsync(connection, pair.Second.TenantId));
    }
}

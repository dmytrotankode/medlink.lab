// Міст до сутностей MedLink (МІС): читання таблиць evomis (cmn_person, org_employee, org_organization, org_department, sys_user_profile,
// sys_profile, mis_patient_card, cmn_enum_record) за повними іменами в схемі МІС.
// Два режими:
//  - окрема база МІС (Lab:MedLink:ConnectionString, роль лише з SELECT): записів у МІС немає;
//  - спільна база (рядок порожній): ЛІС працює як модуль MedLink на evomis-сумісних таблицях у схемі public своєї ж бази.
// Ключі в evomis мають тип uuid, у ЛІС — рядок GUID: параметри передаються без типу, PostgreSQL виводить тип із колонки.
// УСЕ ВИМКНЕНО ЗА ЗАМОВЧУВАННЯМ: Lab:MedLink:Enabled=false.
using System.Data.Common;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;

namespace MedLink.LIS.Api.Services.MedLinkBridge;

public sealed class MedLinkOptions
{
    public const string Section = "Lab:MedLink";

    /// <summary>Головний перемикач. За замовчуванням false: ЛІС працює автономно, пацієнтів і співробітників веде сама.</summary>
    public bool Enabled { get; set; }
    /// <summary>Підключення (роль лише з SELECT) до окремої бази МІС. Порожньо — таблиці MedLink у базі ЛІС (спільна база). Лише зі змінної середовища.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>Схема таблиць МІС.</summary>
    public string Schema { get; set; } = "public";
    /// <summary>Роль ЛІС для працівника МІС, профіль якого не знайдено в <see cref="ProfileRoles"/>. Порожньо — доступ лише після призначення.</summary>
    public string? DefaultLabRole { get; set; }
    /// <summary>
    /// Відповідність «профіль безпеки МІС (sys_profile.caption) → роль ЛІС» (значення з Domain.LabRoles.All).
    /// Профілі лабораторії (назви 16 ролей ЛІС у sys_profile) відповідають своїм ролям без запису тут.
    /// </summary>
    public Dictionary<string, string> ProfileRoles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static MedLinkOptions From(IConfiguration configuration) => configuration.GetSection(Section).Get<MedLinkOptions>() ?? new MedLinkOptions();
}

public sealed record MedLinkEmployee(string Id, string PersonId, string OrganizationId, string? DepartmentId, string? Caption, string? OrganizationName, string? DepartmentName);
public sealed record MedLinkPerson(string Id, string? UserId, string? LastName, string? Name, string? MiddleName, DateTime? Birthday, string? Phone, string? Email, string? Ipn);
public sealed record MedLinkPatient(string CardId, string PersonId, string OrganizationId, string? RegNumber, string? Caption, DateTime? Birthday, string? Phone, string Sex);
public sealed record MedLinkDepartment(string Id, string OrganizationId, string? Caption, string? Code);
public sealed record MedLinkProfile(string UserId, string ProfileId, string? Caption);
public sealed record MedLinkOrganization(string Id, string? Caption, string? FullName, string? Edrpou, string? EhealthId, int? EhealthStatus);

public interface IMedLinkDirectory
{
    /// <summary>Міст увімкнено й підключення задано (окреме або спільне з ЛІС).</summary>
    bool Enabled { get; }
    /// <summary>Таблиці MedLink у базі ЛІС (ЛІС — модуль MedLink). Тоді ЛІС може сама вести картки пацієнтів і співробітників.</summary>
    bool Shared { get; }
    Task<MedLinkPerson?> PersonByIdentityUserAsync(string identityUserId, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkEmployee>> EmployeesOfPersonAsync(string personId, string? identityUserId = null, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkProfile>> ProfilesOfEmployeesAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkDepartment>> DepartmentsAsync(string organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkPatient>> SearchPatientsAsync(string organizationId, string text, int take = 20, CancellationToken ct = default);
    Task<MedLinkPatient?> PatientAsync(string cardId, CancellationToken ct = default);
    Task<MedLinkPerson?> PersonAsync(string personId, CancellationToken ct = default);
    Task<MedLinkOrganization?> OrganizationAsync(string organizationId, CancellationToken ct = default);
}

/// <summary>Запити до таблиць МІС: параметризовані, лише читання.</summary>
public sealed class MedLinkDirectory : IMedLinkDirectory
{
    private readonly string _connectionString;
    private readonly string _schema;
    private readonly Dictionary<string, bool> _columns = new();
    private readonly SemaphoreSlim _columnsLock = new(1, 1);
    public bool Enabled { get; }
    public bool Shared { get; }

    public MedLinkDirectory(IConfiguration configuration) : this(MedLinkOptions.From(configuration), configuration.GetConnectionString("DefaultConnection")) { }

    /// <param name="lisConnectionString">Підключення ЛІС: використовується, якщо окремий рядок МІС не задано (спільна база).</param>
    public MedLinkDirectory(MedLinkOptions o, string? lisConnectionString = null)
    {
        _schema = NormalizeSchema(o.Schema);
        var own = !string.IsNullOrWhiteSpace(o.ConnectionString);
        var source = own ? o.ConnectionString : lisConnectionString;
        Enabled = o.Enabled && !string.IsNullOrWhiteSpace(source);
        Shared = Enabled && !own;
        _connectionString = Enabled
            ? new NpgsqlConnectionStringBuilder(source) { SearchPath = _schema, ApplicationName = "medlink-lab-bridge" }.ConnectionString
            : "";
    }

    private static string NormalizeSchema(string? schema)
    {
        var s = string.IsNullOrWhiteSpace(schema) ? "public" : schema.Trim();
        if (!Regex.IsMatch(s, "^[a-z_][a-z0-9_]*$")) throw new InvalidOperationException($"Некоректна назва схеми MedLink: {s}");
        return s;
    }

    private string T(string table) => $"{_schema}.{table}";

    /// <summary>
    /// Запит у короткій транзакції. Сеансові змінні app.* потрібні політикам RLS спільної бази ЛІС (організація, користувач identity);
    /// у базі evomis вони нічого не змінюють.
    /// </summary>
    private async Task<List<T>> QueryAsync<T>(string sql, Action<NpgsqlCommand> bind, Func<DbDataReader, T> map, CancellationToken ct, string? tenantId = null, string? identityUserId = null)
    {
        if (!Enabled) throw new InvalidOperationException("Міст до MedLink вимкнено (Lab:MedLink:Enabled)");
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        if (tenantId != null || identityUserId != null)
        {
            await using var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true), set_config('app.user_id', @u, true)", connection, tx);
            set.Parameters.AddWithValue("t", Guid.TryParse(tenantId, out var g) ? g.ToString() : "");
            set.Parameters.AddWithValue("u", identityUserId ?? "");
            await set.ExecuteNonQueryAsync(ct);
        }
        var rows = new List<T>();
        await using (var command = new NpgsqlCommand(sql, connection, tx))
        {
            bind(command);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) rows.Add(map(reader));
        }
        await tx.CommitAsync(ct);
        return rows;
    }

    /// <summary>Чи є колонка в таблиці МІС (у дзеркалі ЛІС підмножина колонок evomis).</summary>
    private async Task<bool> HasColumnAsync(string table, string column, CancellationToken ct)
    {
        var key = table + "." + column;
        await _columnsLock.WaitAsync(ct);
        try
        {
            if (_columns.TryGetValue(key, out var known)) return known;
            var found = (await QueryAsync("SELECT 1 FROM information_schema.columns WHERE table_schema = @s AND table_name = @t AND column_name = @c",
                c => { c.Parameters.AddWithValue("s", _schema); c.Parameters.AddWithValue("t", table); c.Parameters.AddWithValue("c", column); }, _ => 1, ct)).Count > 0;
            _columns[key] = found;
            return found;
        }
        finally { _columnsLock.Release(); }
    }

    /// <summary>Параметр без типу: PostgreSQL сам приводить його до типу колонки (uuid в evomis, рядок у ЛІС).</summary>
    private static void Untyped(NpgsqlCommand c, string name, string value) => c.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Unknown) { Value = value });

    private static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
    private static string Id(DbDataReader r, int i) => r.GetValue(i).ToString()!;
    private static DateTime? Date(DbDataReader r, int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);
    private static string Key(string value) => System.Guid.Parse(value).ToString();

    private const string PersonColumns = "id, user_id, last_name, name, middle_name, birthday, phone, email, ipn";
    private static MedLinkPerson MapPerson(DbDataReader r) => new(Id(r, 0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Date(r, 5), Str(r, 6), Str(r, 7), Str(r, 8));

    public async Task<MedLinkPerson?> PersonByIdentityUserAsync(string identityUserId, CancellationToken ct = default) =>
        (await QueryAsync($"SELECT {PersonColumns} FROM {T("cmn_person")} WHERE user_id::text = @id AND record_state = 2 LIMIT 1", c => c.Parameters.AddWithValue("id", identityUserId), MapPerson, ct, identityUserId: identityUserId)).FirstOrDefault();

    public async Task<MedLinkPerson?> PersonAsync(string personId, CancellationToken ct = default) =>
        (await QueryAsync($"SELECT {PersonColumns} FROM {T("cmn_person")} WHERE id = @id LIMIT 1", c => Untyped(c, "id", Key(personId)), MapPerson, ct)).FirstOrDefault();

    public async Task<IReadOnlyList<MedLinkEmployee>> EmployeesOfPersonAsync(string personId, string? identityUserId = null, CancellationToken ct = default)
    {
        var locked = await HasColumnAsync("org_employee", "is_locked", ct) ? "AND coalesce(e.is_locked, false) = false" : "";
        // У спільній базі організація працівника — tenant_id (organization_id може бути не заповнено), а довідник закладів — необов'язковий.
        var organization = Shared ? "coalesce(nullif(e.organization_id::text, ''), e.tenant_id::text)" : "e.organization_id::text";
        return await QueryAsync($@"SELECT e.id, e.person_id, {organization}, e.department_id, e.caption, o.caption, d.caption
                            FROM {T("org_employee")} e
                            {(Shared ? "LEFT " : "")}JOIN {T("org_organization")} o ON o.id::text = {organization}
                            LEFT JOIN {T("org_department")} d ON d.id::text = e.department_id::text
                            WHERE e.person_id = @p AND e.record_state = 2 {locked}",
            c => Untyped(c, "p", Key(personId)),
            r => new MedLinkEmployee(Id(r, 0), Id(r, 1), Id(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)), ct, identityUserId: identityUserId);
    }

    public async Task<IReadOnlyList<MedLinkProfile>> ProfilesOfEmployeesAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct = default)
    {
        if (employeeIds.Count == 0) return Array.Empty<MedLinkProfile>();
        var ids = employeeIds.Select(Key).ToArray();
        return await QueryAsync($@"SELECT u.user_id, u.profile_id, p.caption FROM {T("sys_user_profile")} u
                                   JOIN {T("sys_profile")} p ON p.id = u.profile_id
                                   WHERE u.user_id::text = ANY(@ids) AND u.record_state = 2 AND p.record_state = 2",
            c => c.Parameters.AddWithValue("ids", ids),
            r => new MedLinkProfile(Id(r, 0), Id(r, 1), Str(r, 2)), ct);
    }

    public async Task<IReadOnlyList<MedLinkDepartment>> DepartmentsAsync(string organizationId, CancellationToken ct = default) =>
        await QueryAsync($"SELECT id, organization_id, caption, code FROM {T("org_department")} WHERE organization_id = @o AND record_state = 2 ORDER BY caption",
            c => Untyped(c, "o", Key(organizationId)),
            r => new MedLinkDepartment(Id(r, 0), Id(r, 1), Str(r, 2), Str(r, 3)), ct, tenantId: organizationId);

    public async Task<MedLinkOrganization?> OrganizationAsync(string organizationId, CancellationToken ct = default)
    {
        var ehd = await HasColumnAsync("ehd_organization", "ehealth_id", ct);
        var sql = ehd
            ? $@"SELECT o.id, o.caption, o.full_name, h.edrpou, h.ehealth_id, h.status FROM {T("org_organization")} o
                 LEFT JOIN {T("ehd_organization")} h ON h.organization_id::text = o.id::text AND h.record_state = 2
                 WHERE o.id = @o LIMIT 1"
            : $"SELECT o.id, o.caption, o.full_name, NULL, NULL, NULL FROM {T("org_organization")} o WHERE o.id = @o LIMIT 1";
        return (await QueryAsync(sql, c => Untyped(c, "o", Key(organizationId)),
            r => new MedLinkOrganization(Id(r, 0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), r.IsDBNull(5) ? null : Convert.ToInt32(r.GetValue(5))), ct, tenantId: organizationId)).FirstOrDefault();
    }

    // Стать: перелік Gender у cmn_enum_record; у картці вона може бути порожньою, тоді береться з особи.
    // У спільній базі картка пацієнта MedLink — ord_patient (дзеркало mis_patient_card: той самий id, на неї посилаються направлення й висновки);
    // особою картки є вона сама.
    private string PatientSelect => Shared
        ? $@"SELECT c.id, c.id, c.tenant_id, NULL::text, c.caption, c.birthday, c.phone, coalesce(g.code, upper(left(c.sex, 1))), g.caption
        FROM {T("ord_patient")} c LEFT JOIN {T("cmn_enum_record")} g ON g.id::text = c.gender_id::text WHERE c.record_state = 2 "
        : $@"SELECT c.id, c.person_id, c.organization_id, c.reg_number, c.caption, coalesce(c.birthday, p.birthday), p.phone, g.code, g.caption
        FROM {T("mis_patient_card")} c JOIN {T("cmn_person")} p ON p.id = c.person_id
        LEFT JOIN {T("cmn_enum_record")} g ON g.id::text = coalesce(c.gender_id::text, p.gender_id::text) WHERE c.record_state = 2 ";
    private string PatientOrganization => Shared ? "c.tenant_id" : "c.organization_id";
    private string PatientRegNumber => Shared ? "c.ipn" : "c.reg_number";
    private static MedLinkPatient MapPatient(DbDataReader r) => new(Id(r, 0), Id(r, 1), Id(r, 2), Str(r, 3), Str(r, 4), Date(r, 5), Str(r, 6), SexFrom(Str(r, 7), Str(r, 8)));

    /// <summary>Значення переліку Gender МІС → OrdPatient.Sex. Коди M/F, назви «Чоловік»/«Жінка»; решта (зокрема «Невідомий») — unknown.</summary>
    public static string SexFrom(string? code, string? caption)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (c is "M" or "MALE") return "male";
        if (c is "F" or "FEMALE") return "female";
        var name = (caption ?? "").Trim();
        if (name.StartsWith("Чолов", StringComparison.OrdinalIgnoreCase)) return "male";
        if (name.StartsWith("Жін", StringComparison.OrdinalIgnoreCase)) return "female";
        return "unknown";
    }

    public async Task<IReadOnlyList<MedLinkPatient>> SearchPatientsAsync(string organizationId, string text, int take = 20, CancellationToken ct = default)
    {
        var like = "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        return await QueryAsync(PatientSelect +
                                $"AND {PatientOrganization} = @o AND (c.caption ILIKE @q OR {PatientRegNumber} ILIKE @q OR {(Shared ? "c" : "p")}.phone ILIKE @q OR {(Shared ? "c" : "p")}.ipn ILIKE @q) ORDER BY c.caption LIMIT @take",
            c => { Untyped(c, "o", Key(organizationId)); c.Parameters.AddWithValue("q", like); c.Parameters.AddWithValue("take", Math.Clamp(take, 1, 100)); }, MapPatient, ct, tenantId: organizationId);
    }

    public async Task<MedLinkPatient?> PatientAsync(string cardId, CancellationToken ct = default) =>
        (await QueryAsync(PatientSelect + "AND c.id = @id", c => Untyped(c, "id", Key(cardId)), MapPatient, ct)).FirstOrDefault();
}

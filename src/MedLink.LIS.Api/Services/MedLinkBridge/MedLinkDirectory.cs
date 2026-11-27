// Міст до сутностей MedLink (МІС): читання лише зі схеми МІС за повними іменами. Таблиці МІС не змінюються:
// жодного INSERT/UPDATE/DELETE. ЛІС тримає власні проєкції працівника й пацієнта; міст наповнює їх при вході та виборі пацієнта.
// УСЕ ВИМКНЕНО ЗА ЗАМОВЧУВАННЯМ: Lab:MedLink:Enabled=false. Рядок підключення — лише зі змінної середовища
// (Lab__MedLink__ConnectionString) або сховища секретів; у репозиторії його немає.
using System.Data.Common;
using System.Text.RegularExpressions;
using Npgsql;

namespace MedLink.LIS.Api.Services.MedLinkBridge;

public sealed class MedLinkOptions
{
    public const string Section = "Lab:MedLink";

    /// <summary>Головний перемикач. За замовчуванням false: ЛІС працює автономно, пацієнтів і співробітників веде сама.</summary>
    public bool Enabled { get; set; }
    /// <summary>Підключення (роль лише з SELECT) до бази МІС. Порожньо — міст вважається вимкненим. Лише зі змінної середовища.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>Схема таблиць МІС.</summary>
    public string Schema { get; set; } = "public";
    /// <summary>Роль ЛІС для працівника МІС, профіль якого не знайдено в <see cref="ProfileRoles"/>. Порожньо — доступ лише після призначення.</summary>
    public string? DefaultLabRole { get; set; }
    /// <summary>Відповідність «профіль безпеки МІС → роль ЛІС» (значення з Domain.LabRoles.All).</summary>
    public Dictionary<string, string> ProfileRoles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static MedLinkOptions From(IConfiguration configuration) => configuration.GetSection(Section).Get<MedLinkOptions>() ?? new MedLinkOptions();
}

public sealed record MedLinkEmployee(string Id, string PersonId, string OrganizationId, string? DepartmentId, string? Caption, string? OrganizationName, string? DepartmentName);
public sealed record MedLinkPerson(string Id, string? UserId, string? LastName, string? Name, string? MiddleName, DateTime? Birthday, string? Phone, string? Email, string? Ipn);
public sealed record MedLinkPatient(string CardId, string PersonId, string OrganizationId, string? RegNumber, string? Caption, DateTime? Birthday, string? Phone, string Sex);
public sealed record MedLinkDepartment(string Id, string OrganizationId, string? Caption, string? Code);
public sealed record MedLinkProfile(string UserId, string ProfileId, string? Caption);

public interface IMedLinkDirectory
{
    /// <summary>Міст увімкнено й підключення задано.</summary>
    bool Enabled { get; }
    Task<MedLinkPerson?> PersonByIdentityUserAsync(string identityUserId, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkEmployee>> EmployeesOfPersonAsync(string personId, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkProfile>> ProfilesOfEmployeesAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkDepartment>> DepartmentsAsync(string organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<MedLinkPatient>> SearchPatientsAsync(string organizationId, string text, int take = 20, CancellationToken ct = default);
    Task<MedLinkPatient?> PatientAsync(string cardId, CancellationToken ct = default);
    Task<MedLinkPerson?> PersonAsync(string personId, CancellationToken ct = default);
}

/// <summary>Запити до таблиць МІС: параметризовані, лише читання. Роль підключення потребує SELECT на перелічені таблиці.</summary>
public sealed class MedLinkDirectory : IMedLinkDirectory
{
    private readonly string _connectionString;
    private readonly string _schema;
    public bool Enabled { get; }

    public MedLinkDirectory(IConfiguration configuration) : this(MedLinkOptions.From(configuration)) { }

    public MedLinkDirectory(MedLinkOptions o)
    {
        _schema = NormalizeSchema(o.Schema);
        Enabled = o.Enabled && !string.IsNullOrWhiteSpace(o.ConnectionString);
        _connectionString = Enabled
            ? new NpgsqlConnectionStringBuilder(o.ConnectionString) { SearchPath = _schema, ApplicationName = "medlink-lab-bridge" }.ConnectionString
            : "";
    }

    private static string NormalizeSchema(string? schema)
    {
        var s = string.IsNullOrWhiteSpace(schema) ? "public" : schema.Trim();
        if (!Regex.IsMatch(s, "^[a-z_][a-z0-9_]*$")) throw new InvalidOperationException($"Некоректна назва схеми MedLink: {s}");
        return s;
    }

    private string T(string table) => $"{_schema}.{table}";

    private async Task<List<T>> QueryAsync<T>(string sql, Action<NpgsqlCommand> bind, Func<DbDataReader, T> map, CancellationToken ct)
    {
        if (!Enabled) throw new InvalidOperationException("Міст до MedLink вимкнено (Lab:MedLink:Enabled)");
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        bind(command);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct)) rows.Add(map(reader));
        return rows;
    }

    private static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
    private static DateTime? Date(DbDataReader r, int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);
    private static Guid G(string value) => Guid.Parse(value);

    private const string PersonColumns = "id, user_id, last_name, name, middle_name, birthday, phone, email, ipn";
    private static MedLinkPerson MapPerson(DbDataReader r) => new(r.GetGuid(0).ToString(), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Date(r, 5), Str(r, 6), Str(r, 7), Str(r, 8));

    public async Task<MedLinkPerson?> PersonByIdentityUserAsync(string identityUserId, CancellationToken ct = default) =>
        (await QueryAsync($"SELECT {PersonColumns} FROM {T("cmn_person")} WHERE user_id::text = @id AND record_state = 2 LIMIT 1", c => c.Parameters.AddWithValue("id", identityUserId), MapPerson, ct)).FirstOrDefault();

    public async Task<MedLinkPerson?> PersonAsync(string personId, CancellationToken ct = default) =>
        (await QueryAsync($"SELECT {PersonColumns} FROM {T("cmn_person")} WHERE id = @id LIMIT 1", c => c.Parameters.AddWithValue("id", G(personId)), MapPerson, ct)).FirstOrDefault();

    public async Task<IReadOnlyList<MedLinkEmployee>> EmployeesOfPersonAsync(string personId, CancellationToken ct = default) =>
        await QueryAsync($@"SELECT e.id, e.person_id, e.organization_id, e.department_id, e.caption, o.caption, d.caption
                            FROM {T("org_employee")} e
                            JOIN {T("org_organization")} o ON o.id = e.organization_id
                            LEFT JOIN {T("org_department")} d ON d.id = e.department_id
                            WHERE e.person_id = @p AND e.record_state = 2 AND coalesce(e.is_locked, false) = false",
            c => c.Parameters.AddWithValue("p", G(personId)),
            r => new MedLinkEmployee(r.GetGuid(0).ToString(), r.GetGuid(1).ToString(), r.GetGuid(2).ToString(), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)), ct);

    public async Task<IReadOnlyList<MedLinkProfile>> ProfilesOfEmployeesAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct = default)
    {
        if (employeeIds.Count == 0) return Array.Empty<MedLinkProfile>();
        var ids = employeeIds.Select(G).ToArray();
        return await QueryAsync($@"SELECT u.user_id, u.profile_id, p.caption FROM {T("sys_user_profile")} u
                                   JOIN {T("sys_profile")} p ON p.id = u.profile_id
                                   WHERE u.user_id = ANY(@ids) AND u.record_state = 2 AND p.record_state = 2",
            c => c.Parameters.AddWithValue("ids", ids),
            r => new MedLinkProfile(r.GetGuid(0).ToString(), r.GetGuid(1).ToString(), Str(r, 2)), ct);
    }

    public async Task<IReadOnlyList<MedLinkDepartment>> DepartmentsAsync(string organizationId, CancellationToken ct = default) =>
        await QueryAsync($"SELECT id, organization_id, caption, code FROM {T("org_department")} WHERE organization_id = @o AND record_state = 2 ORDER BY caption",
            c => c.Parameters.AddWithValue("o", G(organizationId)),
            r => new MedLinkDepartment(r.GetGuid(0).ToString(), r.GetGuid(1).ToString(), Str(r, 2), Str(r, 3)), ct);

    // Стать: перелік Gender у cmn_enum_record; у картці вона може бути порожньою, тоді береться з особи.
    private string PatientSelect => $@"SELECT c.id, c.person_id, c.organization_id, c.reg_number, c.caption, coalesce(c.birthday, p.birthday), p.phone, g.code, g.caption
        FROM {T("mis_patient_card")} c JOIN {T("cmn_person")} p ON p.id = c.person_id
        LEFT JOIN {T("cmn_enum_record")} g ON g.id = coalesce(c.gender_id, p.gender_id) WHERE c.record_state = 2 ";
    private static MedLinkPatient MapPatient(DbDataReader r) => new(r.GetGuid(0).ToString(), r.GetGuid(1).ToString(), r.GetGuid(2).ToString(), Str(r, 3), Str(r, 4), Date(r, 5), Str(r, 6), SexFrom(Str(r, 7), Str(r, 8)));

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
                                "AND c.organization_id = @o AND (c.caption ILIKE @q OR c.reg_number ILIKE @q OR p.phone ILIKE @q OR p.ipn ILIKE @q) ORDER BY c.caption LIMIT @take",
            c => { c.Parameters.AddWithValue("o", G(organizationId)); c.Parameters.AddWithValue("q", like); c.Parameters.AddWithValue("take", Math.Clamp(take, 1, 100)); }, MapPatient, ct);
    }

    public async Task<MedLinkPatient?> PatientAsync(string cardId, CancellationToken ct = default) =>
        (await QueryAsync(PatientSelect + "AND c.id = @id", c => c.Parameters.AddWithValue("id", G(cardId)), MapPatient, ct)).FirstOrDefault();
}

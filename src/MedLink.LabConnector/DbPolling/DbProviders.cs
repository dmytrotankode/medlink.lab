// =============================================================================
// MedLink LIS Analyzer Connector — провайдери БД для драйвера «База даних» (FR-TND-032):
// ODBC (будь-яка СУБД із ODBC-драйвером), нативні Npgsql та SQLite. Підстановка іменованих
// параметрів (@name) у позиційні «?» для ODBC.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Data.Common;
using System.Text.RegularExpressions;

namespace MedLink.LabConnector.DbPolling;

public static class DbProviders
{
    private static readonly Regex ParamToken = new(@"(?<![\w@])@(?<n>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);

    public static DbProviderFactory Factory(string? provider) => (provider ?? "odbc").Trim().ToLowerInvariant() switch
    {
        "odbc" => System.Data.Odbc.OdbcFactory.Instance,
        "sqlite" => Microsoft.Data.Sqlite.SqliteFactory.Instance,
        "npgsql" or "postgres" or "postgresql" => Npgsql.NpgsqlFactory.Instance,
        var p => throw new NotSupportedException($"Драйвер БД '{p}' не підтримується (odbc | sqlite | npgsql)"),
    };

    public static DbConnection Open(string? provider, string connectionString)
    {
        var conn = Factory(provider).CreateConnection() ?? throw new InvalidOperationException("Провайдер не створив підключення");
        conn.ConnectionString = connectionString;
        conn.Open();
        return conn;
    }

    /// <summary>Чи містить SQL іменований параметр.</summary>
    public static bool UsesParameter(string sql, string name)
        => ParamToken.Matches(sql).Any(m => string.Equals(m.Groups["n"].Value, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Готує команду: для ODBC «@name» → «?» з параметрами в порядку появи; для інших провайдерів параметри іменовані.
    /// Значення, яких немає у словнику, передаються як NULL.
    /// </summary>
    public static DbCommand CreateCommand(DbConnection conn, string provider, string sql, IReadOnlyDictionary<string, object?> values)
    {
        var cmd = conn.CreateCommand();
        bool positional = string.Equals(provider, "odbc", StringComparison.OrdinalIgnoreCase);
        if (positional)
        {
            var names = new List<string>();
            cmd.CommandText = ParamToken.Replace(sql, m => { names.Add(m.Groups["n"].Value); return "?"; });
            foreach (var n in names) cmd.Parameters.Add(Param(cmd, n, Lookup(values, n)));
        }
        else
        {
            cmd.CommandText = sql;
            foreach (var m in ParamToken.Matches(sql).Select(x => x.Groups["n"].Value).Distinct(StringComparer.OrdinalIgnoreCase))
                cmd.Parameters.Add(Param(cmd, m, Lookup(values, m)));
        }
        return cmd;
    }

    private static object? Lookup(IReadOnlyDictionary<string, object?> values, string name)
        => values.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static DbParameter Param(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        return p;
    }
}

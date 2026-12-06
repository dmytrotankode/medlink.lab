using Npgsql;

namespace MedLink.ExternalSandbox;

public sealed class SandboxDatabaseOptions
{
    /// <summary>Рядок підключення до окремої БД пісочниці (напр. Host=127.0.0.1;Port=5434;Database=medlink_sandbox;Username=postgres;Password=postgres). Порожньо — журнал і стан у пам'яті/файлі.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>Створити базу, якщо її ще немає (потрібне право CREATEDB).</summary>
    public bool CreateDatabase { get; set; } = true;
    /// <summary>Скільки днів зберігати журнал обміну.</summary>
    public int RetentionDays { get; set; } = 30;
}

/// <summary>
/// Окрема база PostgreSQL пісочниці (не база ЛІС): журнал обміну sbx_exchange і знімок стану модулів sbx_state.
/// Створюється під час запуску; недоступна база не зупиняє пісочницю — журнал і стан лишаються в пам'яті/файлі, причина видна в пульті.
/// </summary>
public sealed class SandboxDatabase
{
    private readonly SandboxOptions _o;
    private readonly ILogger<SandboxDatabase> _log;

    public SandboxDatabase(SandboxOptions o, ILogger<SandboxDatabase> log) { _o = o; _log = log; }

    public bool Configured => !string.IsNullOrWhiteSpace(_o.Database.ConnectionString);
    public bool Enabled { get; private set; }
    public string? LastError { get; private set; }
    public string? DatabaseName => Configured ? new NpgsqlConnectionStringBuilder(_o.Database.ConnectionString).Database : null;

    public const string Ddl = """
        CREATE TABLE IF NOT EXISTS sbx_exchange (
          id bigserial PRIMARY KEY,
          at timestamptz NOT NULL,
          direction varchar(8) NOT NULL,
          module varchar(32) NOT NULL,
          operation varchar(64),
          method varchar(10),
          path varchar(1000),
          tenant_id varchar(64),
          correlation_id varchar(128),
          http_status integer,
          duration_ms integer NOT NULL DEFAULT 0,
          request_body text,
          response_body text,
          note varchar(1000),
          scenario varchar(200),
          source varchar(32));
        CREATE INDEX IF NOT EXISTS ix_sbx_exchange_at ON sbx_exchange (at DESC);
        CREATE INDEX IF NOT EXISTS ix_sbx_exchange_module_at ON sbx_exchange (module, at DESC);
        CREATE INDEX IF NOT EXISTS ix_sbx_exchange_correlation ON sbx_exchange (correlation_id) WHERE correlation_id IS NOT NULL;
        CREATE TABLE IF NOT EXISTS sbx_state (
          id varchar(32) PRIMARY KEY,
          data jsonb NOT NULL,
          updated_at timestamptz NOT NULL);
        """;

    /// <summary>Створює базу (якщо її немає) і таблиці. Повертає true, якщо база готова.</summary>
    public bool Initialize()
    {
        if (!Configured) return false;
        try
        {
            var cs = new NpgsqlConnectionStringBuilder(_o.Database.ConnectionString) { Timeout = 10 };
            if (_o.Database.CreateDatabase && !string.IsNullOrWhiteSpace(cs.Database))
            {
                using var admin = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(cs.ConnectionString) { Database = "postgres", Pooling = false }.ConnectionString);
                admin.Open();
                using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @n", admin);
                exists.Parameters.AddWithValue("n", cs.Database!);
                if (exists.ExecuteScalar() == null)
                {
                    using var create = new NpgsqlCommand($"CREATE DATABASE \"{cs.Database!.Replace("\"", "")}\"", admin);
                    create.ExecuteNonQuery();
                    _log.LogInformation("Створено базу пісочниці {Db}", cs.Database);
                }
            }
            using var conn = new NpgsqlConnection(cs.ConnectionString);
            conn.Open();
            using var ddl = new NpgsqlCommand(Ddl, conn);
            ddl.ExecuteNonQuery();
            Enabled = true; LastError = null;
            return true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException or System.Net.Sockets.SocketException)
        {
            Enabled = false; LastError = ex.Message;
            _log.LogWarning("База пісочниці недоступна ({Error}): журнал обміну й стан тримаються в пам'яті/файлі", ex.Message);
            return false;
        }
    }

    public NpgsqlConnection Open()
    {
        var c = new NpgsqlConnection(_o.Database.ConnectionString);
        c.Open();
        return c;
    }

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var c = new NpgsqlConnection(_o.Database.ConnectionString);
        await c.OpenAsync(ct);
        return c;
    }

    /// <summary>Знімок стану модулів (JSON) або null.</summary>
    public string? LoadState(string id = "main")
    {
        if (!Enabled) return null;
        using var c = Open();
        using var q = new NpgsqlCommand("SELECT data::text FROM sbx_state WHERE id = @id", c);
        q.Parameters.AddWithValue("id", id);
        return q.ExecuteScalar() as string;
    }

    public void SaveState(string json, string id = "main")
    {
        if (!Enabled) return;
        using var c = Open();
        using var q = new NpgsqlCommand("INSERT INTO sbx_state (id, data, updated_at) VALUES (@id, @d::jsonb, now()) ON CONFLICT (id) DO UPDATE SET data = EXCLUDED.data, updated_at = EXCLUDED.updated_at", c);
        q.Parameters.AddWithValue("id", id);
        q.Parameters.AddWithValue("d", json);
        q.ExecuteNonQuery();
    }
}

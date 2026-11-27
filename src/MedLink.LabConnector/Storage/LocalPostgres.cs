using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MedLink.LabConnector.Configuration;
using Npgsql;

namespace MedLink.LabConnector.Storage;

public sealed class LocalPostgres : IHostedService
{
    public const string DatabaseName = "offline_buffer";
    public const string Superuser = "postgres";

    private readonly ConnectorPaths _paths;
    private readonly ILogger<LocalPostgres> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _connectionString;

    public LocalPostgres(ConnectorPaths paths, ILogger<LocalPostgres> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public string? ConnectionString => _connectionString;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => StopServerAsync();

    public async Task<string> StartServerAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_connectionString != null) return _connectionString;
            var pgCtl = Tool("pg_ctl");
            if (!File.Exists(pgCtl))
                throw new InvalidOperationException($"Не знайдено вбудований PostgreSQL коннектора: {pgCtl}");
            var dataDir = _paths.PostgresDataDir;
            Directory.CreateDirectory(_paths.LogsDir);
            if (!File.Exists(Path.Combine(dataDir, "PG_VERSION")))
            {
                await RunAsync(Tool("initdb"), new[] { "-D", dataDir, "-U", Superuser, "-A", "trust", "-E", "UTF8", "--locale=C" }, true, ct);
                _logger.LogInformation("Вбудований PostgreSQL: створено каталог даних {DataDir}", dataDir);
            }
            if (await RunAsync(pgCtl, new[] { "status", "-D", dataDir }, true, ct, allowFailure: true) == 0)
                await RunAsync(pgCtl, new[] { "stop", "-D", dataDir, "-m", "fast", "-w" }, true, ct);
            var port = FreePort();
            await RunAsync(pgCtl, new[] { "start", "-D", dataDir, "-w", "-t", "60", "-l", Path.Combine(_paths.LogsDir, "postgres.log"), "-o", $"-p {port} -h 127.0.0.1" }, false, ct);
            _connectionString = new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = port, Username = Superuser, Database = DatabaseName }.ConnectionString;
            _logger.LogInformation("Вбудований PostgreSQL запущено: 127.0.0.1:{Port}, дані {DataDir}", port, dataDir);
            return _connectionString;
        }
        finally { _gate.Release(); }
    }

    public async Task StopServerAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_connectionString == null) return;
            await RunAsync(Tool("pg_ctl"), new[] { "stop", "-D", _paths.PostgresDataDir, "-m", "fast", "-w" }, true, CancellationToken.None);
            _connectionString = null;
            _logger.LogInformation("Вбудований PostgreSQL зупинено");
        }
        finally { _gate.Release(); }
    }

    private string Tool(string name) => Path.Combine(_paths.PostgresBinDir, OperatingSystem.IsWindows() ? name + ".exe" : name);

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task<int> RunAsync(string file, IEnumerable<string> args, bool captureOutput, CancellationToken ct, bool allowFailure = false)
    {
        var info = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = captureOutput,
            RedirectStandardError = captureOutput
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Не вдалося запустити {file}");
        var output = "";
        if (captureOutput)
        {
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            output = ((await stdout) + (await stderr)).Trim();
        }
        else
        {
            await process.WaitForExitAsync(ct);
        }
        if (process.ExitCode != 0 && !allowFailure)
            throw new InvalidOperationException($"{Path.GetFileName(file)} завершився з кодом {process.ExitCode}: {output}");
        return process.ExitCode;
    }
}

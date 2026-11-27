// =============================================================================
// MedLink LIS Analyzer Connector — сканер штрихкодів на ПК коннектора (FR-TND-033).
// Для приладів без власного зчитувача: скан пробірки → замовлення із сервера ЛІС → позиція стійки →
// завдання приладу за позицією (ідентифікатор проби = позиція/номер за SampleIdFormat).
// Джерела сканування: COM (послідовний сканер) та HID («клавіатурний» сканер: сторінка /scan коннектора).
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Services;
using MedLink.LabConnector.Sessions;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Transport;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LabConnector.Scanner;

/// <summary>Збирає рядки (штрихкоди) з потоку байтів COM-сканера; роздільник — CR, LF або CRLF.</summary>
public sealed class ScanLineAssembler
{
    private readonly StringBuilder _buf = new();
    public event Action<string>? LineScanned;

    public void Feed(byte[] data)
    {
        foreach (var b in data)
        {
            if (b is 0x0D or 0x0A)
            {
                if (_buf.Length > 0) { var line = _buf.ToString().Trim(); _buf.Clear(); if (line.Length > 0) LineScanned?.Invoke(line); }
            }
            else if (b >= 0x20 && _buf.Length < 128) _buf.Append((char)b);
        }
    }
}

public sealed record ScanOutcome(bool Ok, string Message, int Position = 0, string? SampleId = null, string? Barcode = null);

public sealed class ScannerService : BackgroundService
{
    private readonly ConfigStore _config;
    private readonly AnalyzerManager _manager;
    private readonly IOrderSource _orders;
    private readonly RackPositionMap _map;
    private readonly ILogger<ScannerService> _logger;
    private readonly Dictionary<string, (string Fingerprint, ITransport Transport)> _readers = new();

    public ScannerService(ConfigStore config, AnalyzerManager manager, Pipeline.ResultPipeline pipeline, RackPositionMap map, ILogger<ScannerService> logger)
    {
        _config = config;
        _manager = manager;
        _orders = pipeline;
        _map = map;
        _logger = logger;
        pipeline.BarcodeResolver = map;
    }

    public RackPositionMap Positions => _map;

    /// <summary>Знаходить налаштування сканера приладу (за id або кодом).</summary>
    private AnalyzerConfigDto? FindAnalyzer(string? idOrCode)
    {
        var withScanner = _config.Current.Analyzers.Where(a => a.Scanner != null).ToList();
        if (string.IsNullOrWhiteSpace(idOrCode)) return withScanner.Count == 1 ? withScanner[0] : null;
        return withScanner.FirstOrDefault(a => a.AnalyzerId == idOrCode || string.Equals(a.Code, idOrCode, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Обробка скану: замовлення → позиція → завдання приладу. Публічний для тестів і HTTP-сторінки /scan.</summary>
    public async Task<ScanOutcome> HandleScanAsync(string? analyzerIdOrCode, string barcode, CancellationToken ct)
    {
        barcode = (barcode ?? "").Trim();
        if (barcode.Length == 0) return new ScanOutcome(false, "Порожній штрихкод");
        var cfg = FindAnalyzer(analyzerIdOrCode);
        if (cfg == null) return new ScanOutcome(false, "Прилад зі сканером не знайдено (вкажіть прилад)");
        var session = _manager.Find(cfg.AnalyzerId);
        if (session == null) return new ScanOutcome(false, $"Сесія приладу {cfg.Code} не запущена");

        var order = await _orders.GetByBarcodeAsync(barcode, cfg, ct);
        if (order == null || order.Tests.Count == 0) return new ScanOutcome(false, $"Для штрихкоду {barcode} немає завдань для приладу {cfg.Code}", Barcode: barcode);

        var entry = _map.Assign(cfg.AnalyzerId, barcode, cfg.Scanner!);
        var task = new AnalyzerOrderDto
        {
            Barcode = entry.SampleId, OrderNumber = order.OrderNumber, Priority = order.Priority, SampleType = order.SampleType,
            Patient = order.Patient, Tests = order.Tests,
        };
        try { await session.SendOrdersAsync(new[] { task }, ct); }
        catch (Exception ex)
        {
            _logger.LogWarning("[{Code}] завдання для позиції {Pos} не передано приладу: {Error}", cfg.Code, entry.Position, ex.Message);
            return new ScanOutcome(false, $"Завдання не передано приладу: {ex.Message}", entry.Position, entry.SampleId, barcode);
        }
        // Початок аналітичного процесу фіксується за справжнім штрихкодом пробірки (SendOrders повідомив лише ідентифікатор позиції)
        try { await _orders.OnDispatchedAsync(cfg, new[] { barcode }, DateTime.UtcNow, ct); }
        catch (Exception ex) { _logger.LogDebug("[{Code}] dispatched {Barcode}: {Error}", cfg.Code, barcode, ex.Message); }
        _logger.LogInformation("[{Code}] скан {Barcode} → позиція {Pos} (№{Seq}), завдань {Count}", cfg.Code, barcode, entry.Position, entry.Sequence, task.Tests.Count);
        return new ScanOutcome(true, $"Проба {barcode} → позиція {entry.Position}, завдань: {task.Tests.Count}", entry.Position, entry.SampleId, barcode);
    }

    // ------------------------------------------------------------------ COM-сканери

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(2000, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SyncReadersAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogWarning("Сканери штрихкодів: {Error}", ex.Message); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); } catch { break; }
        }
        foreach (var (_, r) in _readers) { try { await r.Transport.DisposeAsync(); } catch { } }
        _readers.Clear();
    }

    /// <summary>Синхронізує COM-читачі з конфігурацією (публічний для тестів із підставним транспортом).</summary>
    public async Task SyncReadersAsync(CancellationToken ct, Func<AnalyzerConnectionDto, ILogger, ITransport>? transportFactory = null)
    {
        var wanted = _config.Current.Analyzers.Where(a => a.Scanner != null && string.Equals(a.Scanner.Mode, "COM", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(a.Scanner.ComPort)).ToList();
        foreach (var (id, r) in _readers.ToList())
        {
            var a = wanted.FirstOrDefault(x => x.AnalyzerId == id);
            if (a == null || Fingerprint(a) != r.Fingerprint) { _readers.Remove(id); try { await r.Transport.DisposeAsync(); } catch { } }
        }
        foreach (var a in wanted.Where(a => !_readers.ContainsKey(a.AnalyzerId)))
        {
            var conn = new AnalyzerConnectionDto { Mode = "COM", ComPort = a.Scanner!.ComPort, BaudRate = a.Scanner.BaudRate };
            ITransport transport = transportFactory != null ? transportFactory(conn, _logger) : new SerialTransport(conn, _logger);
            var asm = new ScanLineAssembler();
            var analyzerId = a.AnalyzerId;
            asm.LineScanned += line => _ = Task.Run(async () =>
            {
                var res = await HandleScanAsync(analyzerId, line, CancellationToken.None);
                if (!res.Ok) _logger.LogWarning("Скан {Barcode}: {Message}", line, res.Message);
            });
            transport.DataReceived += asm.Feed;
            await transport.StartAsync(ct);
            _readers[a.AnalyzerId] = (Fingerprint(a), transport);
            _logger.LogInformation("[{Code}] сканер штрихкодів: {Transport}", a.Code, transport.Description);
        }
    }

    private static string Fingerprint(AnalyzerConfigDto a) => $"{a.Scanner!.ComPort}|{a.Scanner.BaudRate}";
}

/// <summary>HTTP-вхід для «клавіатурних» (HID) сканерів і ручного введення: сторінка /scan та POST /api/scan.</summary>
public static class ScannerEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/scan", () => Results.Content(Page, "text/html; charset=utf-8"));
        app.MapPost("/api/scan", async (ScannerService svc, HttpRequest req, CancellationToken ct) =>
        {
            var o = await svc.HandleScanAsync(req.Query["analyzer"].ToString(), req.Query["barcode"].ToString(), ct);
            return Results.Json(o, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web), statusCode: o.Ok ? 200 : 422);
        });
        app.MapGet("/api/scan/rack", (ScannerService svc, HttpRequest req) => Results.Json(svc.Positions.Entries(req.Query["analyzer"].ToString()), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        app.MapPost("/api/scan/reset", (ScannerService svc, HttpRequest req) => { svc.Positions.Reset(req.Query["analyzer"].ToString()); return Results.Json(new { ok = true, message = "Нова стійка: позиції почнуться спочатку" }); });
    }

    private const string Page = @"<!doctype html><html lang=""uk""><head><meta charset=""utf-8""><title>Сканер штрихкодів — MedLink Connector</title>
<style>body{font-family:Segoe UI,Arial,sans-serif;margin:24px;max-width:720px}input{font-size:20px;padding:8px;width:100%;box-sizing:border-box}.ok{color:#2e7d32}.err{color:#c62828}li{margin:4px 0}</style></head>
<body><h2>Сканер штрихкодів</h2>
<p>Наведіть курсор на поле і скануйте пробірки: кожна отримує наступну позицію стійки, прилад отримує завдання за позицією.</p>
<label>Прилад (код або порожньо, якщо один): <input id=""an"" placeholder=""код приладу""></label><br><br>
<input id=""bc"" autofocus autocomplete=""off"" placeholder=""Штрихкод проби (сканер надсилає Enter)"" data-guide-id=""scanner-input"">
<p><button id=""reset"">Нова стійка</button></p><ul id=""log""></ul>
<script>
const log=document.getElementById('log'),bc=document.getElementById('bc'),an=document.getElementById('an');
function add(t,ok){const li=document.createElement('li');li.className=ok?'ok':'err';li.textContent=new Date().toLocaleTimeString()+' — '+t;log.prepend(li);}
bc.addEventListener('keydown',async e=>{if(e.key!=='Enter')return;const v=bc.value.trim();bc.value='';if(!v)return;
 try{const r=await fetch('/api/scan?analyzer='+encodeURIComponent(an.value)+'&barcode='+encodeURIComponent(v),{method:'POST'});const j=await r.json();add(j.message,j.ok);}catch(x){add('Помилка: '+x.message,false);}});
document.getElementById('reset').onclick=async()=>{const r=await fetch('/api/scan/reset?analyzer='+encodeURIComponent(an.value),{method:'POST'});const j=await r.json();add(j.message,true);};
</script></body></html>";
}

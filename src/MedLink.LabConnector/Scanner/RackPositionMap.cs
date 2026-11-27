// =============================================================================
// MedLink LIS Analyzer Connector — стійка проб приладу без власного зчитувача (FR-TND-033):
// пробірка, відскановану сканером коннектора, отримує позицію (і наскрізний номер) у стійці;
// прилад працює із завданням за позицією, а результати, що повертаються за позицією,
// зіставляються з відсканованим штрихкодом пробірки.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text.Json;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LabConnector.Scanner;

public sealed class RackEntry
{
    public int Position { get; set; }
    public int Sequence { get; set; }
    public string SampleId { get; set; } = "";
    public string Barcode { get; set; } = "";
    public DateTime ScannedAt { get; set; }
}

public sealed class RackState
{
    public int NextPosition { get; set; }
    public int Sequence { get; set; }
    public List<RackEntry> Entries { get; set; } = new();
}

/// <summary>Визначає, до якої проби належить результат, що прийшов за позицією.</summary>
public interface IBarcodeResolver
{
    /// <summary>token — ідентифікатор проби / номер позиції з повідомлення приладу.</summary>
    bool TryResolve(string analyzerId, string token, out string barcode);
}

public sealed class RackPositionMap : IBarcodeResolver
{
    private readonly object _lock = new();
    private readonly Dictionary<string, RackState> _racks = new();
    private readonly string? _path;

    public RackPositionMap(string? path = null)
    {
        _path = path;
        if (path != null && File.Exists(path))
        {
            try { _racks = JsonSerializer.Deserialize<Dictionary<string, RackState>>(File.ReadAllText(path)) ?? new(); }
            catch { _racks = new(); }
        }
    }

    /// <summary>Призначає наступну позицію пробі; повторне сканування того самого штрихкоду повертає наявну позицію.</summary>
    public RackEntry Assign(string analyzerId, string barcode, AnalyzerScannerDto cfg)
    {
        lock (_lock)
        {
            if (!_racks.TryGetValue(analyzerId, out var rack)) _racks[analyzerId] = rack = new RackState { NextPosition = cfg.FirstPosition };
            var existing = rack.Entries.FirstOrDefault(e => e.Barcode == barcode);
            if (existing != null) return existing;
            int first = cfg.FirstPosition, last = cfg.FirstPosition + Math.Max(1, cfg.MaxPositions) - 1;
            if (rack.NextPosition < first || rack.NextPosition > last) rack.NextPosition = first;
            var pos = rack.NextPosition;
            rack.NextPosition = pos >= last ? first : pos + 1;
            rack.Sequence++;
            // нова стійка: позиція, що використовується повторно, витісняє попередню пробірку
            rack.Entries.RemoveAll(e => e.Position == pos);
            var entry = new RackEntry
            {
                Position = pos, Sequence = rack.Sequence, Barcode = barcode, ScannedAt = DateTime.UtcNow,
                SampleId = (string.IsNullOrWhiteSpace(cfg.SampleIdFormat) ? "{pos}" : cfg.SampleIdFormat)
                    .Replace("{pos}", pos.ToString()).Replace("{seq}", rack.Sequence.ToString()),
            };
            rack.Entries.Add(entry);
            Save();
            return entry;
        }
    }

    public bool TryResolve(string analyzerId, string token, out string barcode)
    {
        barcode = "";
        if (string.IsNullOrWhiteSpace(token)) return false;
        token = token.Trim();
        lock (_lock)
        {
            if (!_racks.TryGetValue(analyzerId, out var rack)) return false;
            var e = rack.Entries.FirstOrDefault(x => x.SampleId == token)
                    ?? (int.TryParse(token.TrimStart('0').Length == 0 ? "0" : token.TrimStart('0'), out var pos) ? rack.Entries.FirstOrDefault(x => x.Position == pos) : null);
            if (e == null) return false;
            barcode = e.Barcode;
            return true;
        }
    }

    public IReadOnlyList<RackEntry> Entries(string analyzerId)
    {
        lock (_lock) return _racks.TryGetValue(analyzerId, out var r) ? r.Entries.OrderBy(e => e.Position).ToList() : new List<RackEntry>();
    }

    /// <summary>Нова стійка: позиції починаються спочатку, зіставлення очищується.</summary>
    public void Reset(string analyzerId)
    {
        lock (_lock) { _racks.Remove(analyzerId); Save(); }
    }

    private void Save()
    {
        if (_path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_racks));
        }
        catch { /* стан стійки — зручність, не критично */ }
    }
}

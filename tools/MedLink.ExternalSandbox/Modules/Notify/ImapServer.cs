using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MedLink.ExternalSandbox.Modules.Notify;

/// <summary>
/// Мінімальний IMAP4rev1-сервер скриньки лабораторії (Sandbox:Notify:Imap) — замість GreenMail, коли контейнера немає.
/// Підтримує рівно те, чим користується ImapMailInbox ЛІС (MailKit): CAPABILITY, LOGIN (атом, рядок у лапках або літерал), LIST, SELECT/EXAMINE,
/// SEARCH / UID SEARCH (ALL, UNSEEN, SEEN), FETCH / UID FETCH (UID, FLAGS, RFC822.SIZE, BODY[], BODY.PEEK[]), STORE / UID STORE (±FLAGS[.SILENT]),
/// NOOP, CHECK, CLOSE, LOGOUT. Без TLS: у ЛІС Lab:Mail:Imap:UseSsl=false (STARTTLS не оголошується). Лише для стенду.
/// </summary>
public sealed class ImapServer : BackgroundService
{
    private readonly SandboxOptions _o;
    private readonly SandboxStore _store;
    private readonly SandboxJournal _journal;
    private readonly ILogger<ImapServer> _log;
    private TcpListener? _listener;

    public ImapServer(SandboxOptions o, SandboxStore store, SandboxJournal journal, ILogger<ImapServer> log) { _o = o; _store = store; _journal = journal; _log = log; }

    /// <summary>Порт, на якому слухає сервер (для Port=0 — вибраний системою); 0 — сервер не запущено.</summary>
    public int BoundPort { get; private set; }

    public override Task StartAsync(CancellationToken ct)
    {
        var imap = _o.Notify.Imap;
        if (!imap.Enabled) return Task.CompletedTask;
        _listener = new TcpListener(IPAddress.TryParse(imap.Host, out var ip) ? ip : IPAddress.Loopback, Math.Max(0, imap.Port));
        _listener.Start();
        BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _log.LogInformation("IMAP пісочниці слухає {Host}:{Port}", imap.Host, BoundPort);
        return base.StartAsync(ct);
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        _listener?.Stop();
        await base.StopAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (_listener == null) return;
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(ct); }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { break; }
            _ = Task.Run(() => SessionAsync(client, ct), ct);
        }
    }

    private async Task SessionAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var s = new ImapSession(client.GetStream(), _o.Notify.Imap, _store);
        try { await s.RunAsync(timeout.Token); }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException) { }
        catch (Exception ex) { _log.LogWarning(ex, "IMAP: сесію перервано"); }
        if (s.Fetched > 0 || s.Error != null)
            _journal.Note("notify", s.Error ?? $"IMAP: клієнт {s.User} прочитав листів: {s.Fetched}", source: "imap");
    }
}

/// <summary>Одна сесія IMAP. Відповідає на команди рядок за рядком; тіло листа віддається літералом.</summary>
public sealed class ImapSession
{
    private readonly Stream _net;
    private readonly NotifyImapOptions _o;
    private readonly SandboxStore _store;
    private bool _auth, _selected, _readOnly;
    private const string Caps = "IMAP4rev1";

    public ImapSession(Stream net, NotifyImapOptions o, SandboxStore store) { _net = net; _o = o; _store = store; }

    public int Fetched { get; private set; }
    public string? User { get; private set; }
    public string? Error { get; private set; }

    public async Task RunAsync(CancellationToken ct)
    {
        await WriteAsync($"* OK [CAPABILITY {Caps}] MedLink sandbox IMAP ready\r\n", ct);
        while (!ct.IsCancellationRequested)
        {
            var line = await ReadCommandAsync(ct);
            if (line == null) return;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var tokens = Tokenize(line);
            if (tokens.Count < 2) { await WriteAsync("* BAD Invalid command\r\n", ct); continue; }
            var tag = tokens[0];
            var cmd = tokens[1].ToUpperInvariant();
            var args = tokens.Skip(2).ToList();
            var uid = false;
            if (cmd == "UID" && args.Count > 0) { uid = true; cmd = args[0].ToUpperInvariant(); args = args.Skip(1).ToList(); }
            if (!await HandleAsync(tag, cmd, args, uid, ct)) return;
        }
    }

    private async Task<bool> HandleAsync(string tag, string cmd, List<string> args, bool uid, CancellationToken ct)
    {
        switch (cmd)
        {
            case "CAPABILITY":
                await WriteAsync($"* CAPABILITY {Caps}\r\n{tag} OK CAPABILITY completed\r\n", ct); return true;
            case "NOOP" or "CHECK":
                await WriteAsync($"{tag} OK {cmd} completed\r\n", ct); return true;
            case "LOGOUT":
                await WriteAsync($"* BYE MedLink sandbox IMAP logging out\r\n{tag} OK LOGOUT completed\r\n", ct); return false;
            case "LOGIN":
                if (args.Count < 2 || args[0] != _o.User || args[1] != _o.Password)
                {
                    Error = $"IMAP: невдалий вхід «{(args.Count > 0 ? args[0] : "")}»";
                    await WriteAsync($"{tag} NO [AUTHENTICATIONFAILED] Invalid credentials\r\n", ct); return true;
                }
                _auth = true; User = args[0];
                await WriteAsync($"{tag} OK [CAPABILITY {Caps}] LOGIN completed\r\n", ct); return true;
        }
        if (!_auth) { await WriteAsync($"{tag} NO Not authenticated\r\n", ct); return true; }
        switch (cmd)
        {
            case "LIST" or "LSUB":
            {
                var pattern = args.Count > 1 ? args[1] : "";
                var sb = new StringBuilder();
                if (pattern == "") sb.Append($"* {cmd} (\\Noselect) \"/\" \"\"\r\n");
                else if (pattern is "*" or "%" || pattern.Equals("INBOX", StringComparison.OrdinalIgnoreCase)) sb.Append($"* {cmd} (\\HasNoChildren) \"/\" INBOX\r\n");
                await WriteAsync(sb + $"{tag} OK {cmd} completed\r\n", ct); return true;
            }
            case "SELECT" or "EXAMINE":
            {
                if (args.Count == 0 || !args[0].Equals("INBOX", StringComparison.OrdinalIgnoreCase)) { await WriteAsync($"{tag} NO [NONEXISTENT] Mailbox does not exist\r\n", ct); return true; }
                _selected = true; _readOnly = cmd == "EXAMINE";
                var (count, next, unseen) = Stats();
                var sb = new StringBuilder();
                sb.Append("* FLAGS (\\Answered \\Flagged \\Deleted \\Seen \\Draft)\r\n");
                sb.Append("* OK [PERMANENTFLAGS (\\Answered \\Flagged \\Deleted \\Seen \\Draft)] Flags permitted\r\n");
                sb.Append($"* {count} EXISTS\r\n* 0 RECENT\r\n");
                if (unseen > 0) sb.Append($"* OK [UNSEEN {unseen}] First unseen\r\n");
                sb.Append("* OK [UIDVALIDITY 1] UIDs valid\r\n");
                sb.Append($"* OK [UIDNEXT {next}] Predicted next UID\r\n");
                sb.Append($"{tag} OK [{(_readOnly ? "READ-ONLY" : "READ-WRITE")}] {cmd} completed\r\n");
                await WriteAsync(sb.ToString(), ct); return true;
            }
            case "STATUS":
            {
                var (count, next, _) = Stats();
                int unseenCount;
                lock (_store.Gate) unseenCount = _store.State.Mailbox.Count(m => !m.Seen);
                await WriteAsync($"* STATUS INBOX (MESSAGES {count} UIDNEXT {next} UIDVALIDITY 1 UNSEEN {unseenCount} RECENT 0)\r\n{tag} OK STATUS completed\r\n", ct); return true;
            }
        }
        if (!_selected) { await WriteAsync($"{tag} NO No mailbox selected\r\n", ct); return true; }
        switch (cmd)
        {
            case "CLOSE" or "UNSELECT":
                _selected = false;
                await WriteAsync($"{tag} OK {cmd} completed\r\n", ct); return true;
            case "EXPUNGE":
                await WriteAsync($"{tag} OK EXPUNGE completed\r\n", ct); return true;
            case "SEARCH":
            {
                var crit = string.Join(" ", args).ToUpperInvariant();
                List<(int Seq, MailRec M)> list;
                lock (_store.Gate) list = Messages();
                var onlySeen = System.Text.RegularExpressions.Regex.IsMatch(crit, @"(^|\s)SEEN(\s|$)");
                var hits = list.Where(x => crit.Contains("UNSEEN") ? !x.M.Seen : !onlySeen || x.M.Seen).Select(x => uid ? x.M.Uid : x.Seq);
                await WriteAsync($"* SEARCH{string.Concat(hits.Select(h => " " + h))}\r\n{tag} OK SEARCH completed\r\n", ct); return true;
            }
            case "FETCH":
            {
                if (args.Count < 2) { await WriteAsync($"{tag} BAD FETCH needs a set and items\r\n", ct); return true; }
                var items = string.Join(" ", args.Skip(1)).ToUpperInvariant();
                List<(int Seq, MailRec M)> list;
                lock (_store.Gate) list = Messages();
                foreach (var (seq, m) in Select(list, args[0], uid))
                {
                    var parts = new List<string>();
                    if (uid || items.Contains("UID")) parts.Add($"UID {m.Uid}");
                    var body = items.Contains("BODY[]") || items.Contains("BODY.PEEK[]") || items.Contains("RFC822)") || items.EndsWith("RFC822");
                    var raw = body || items.Contains("RFC822.SIZE") ? Encoding.UTF8.GetBytes(Mime(m, _o.Address)) : null;
                    if (body && !items.Contains("BODY.PEEK[]") && !_readOnly) lock (_store.Gate) { m.Seen = true; _store.Touch(); }
                    if (items.Contains("FLAGS")) parts.Add($"FLAGS ({(m.Seen ? "\\Seen" : "")})");
                    if (items.Contains("INTERNALDATE")) parts.Add($"INTERNALDATE \"{m.Date.ToString("dd-MMM-yyyy HH:mm:ss", CultureInfo.InvariantCulture)} +0000\"");
                    if (items.Contains("RFC822.SIZE")) parts.Add($"RFC822.SIZE {raw!.Length}");
                    var head = $"* {seq} FETCH ({string.Join(" ", parts)}";
                    if (body)
                    {
                        await WriteAsync($"{head}{(parts.Count > 0 ? " " : "")}BODY[] {{{raw!.Length}}}\r\n", ct);
                        await _net.WriteAsync(raw, ct);
                        await WriteAsync(")\r\n", ct);
                        Fetched++;
                    }
                    else await WriteAsync(head + ")\r\n", ct);
                }
                await WriteAsync($"{tag} OK FETCH completed\r\n", ct); return true;
            }
            case "STORE":
            {
                if (args.Count < 3) { await WriteAsync($"{tag} BAD STORE needs a set, an action and flags\r\n", ct); return true; }
                var action = args[1].ToUpperInvariant();
                var seen = string.Join(" ", args.Skip(2)).Contains("\\SEEN", StringComparison.OrdinalIgnoreCase);
                List<(int Seq, MailRec M)> list;
                lock (_store.Gate) list = Messages();
                var sb = new StringBuilder();
                foreach (var (seq, m) in Select(list, args[0], uid))
                {
                    if (!_readOnly && seen)
                        lock (_store.Gate) { m.Seen = !action.StartsWith('-'); _store.Touch(); }
                    if (!action.EndsWith(".SILENT")) sb.Append($"* {seq} FETCH ({(uid ? $"UID {m.Uid} " : "")}FLAGS ({(m.Seen ? "\\Seen" : "")}))\r\n");
                }
                await WriteAsync(sb + $"{tag} OK STORE completed\r\n", ct); return true;
            }
            default:
                await WriteAsync($"{tag} BAD Command {cmd} is not supported by the sandbox\r\n", ct); return true;
        }
    }

    private (int Count, long Next, int FirstUnseen) Stats()
    {
        lock (_store.Gate)
        {
            var list = Messages();
            return (list.Count, _store.State.MailUidNext, list.FirstOrDefault(x => !x.M.Seen).Seq);
        }
    }

    private List<(int Seq, MailRec M)> Messages() => _store.State.Mailbox.OrderBy(m => m.Uid).Select((m, i) => (i + 1, m)).ToList();

    /// <summary>Набір повідомлень IMAP: «1», «2:4», «1,3», «5:*» — номери за порядком або UID.</summary>
    public static IEnumerable<(int Seq, MailRec M)> Select(List<(int Seq, MailRec M)> list, string set, bool uid)
    {
        long Key((int Seq, MailRec M) x) => uid ? x.M.Uid : x.Seq;
        var max = list.Count == 0 ? 0 : list.Max(Key);
        var ranges = set.Split(',').Select(part =>
        {
            var ab = part.Split(':');
            long P(string s) => s == "*" ? max : long.TryParse(s, out var v) ? v : -1;
            var a = P(ab[0]); var b = ab.Length > 1 ? P(ab[1]) : a;
            return (Lo: Math.Min(a, b), Hi: Math.Max(a, b));
        }).ToList();
        return list.Where(x => ranges.Any(r => Key(x) >= r.Lo && Key(x) <= r.Hi));
    }

    /// <summary>Лист у форматі RFC 5322 / MIME (UTF-8, base64), з вкладенням — multipart/mixed.</summary>
    public static string Mime(MailRec m, string to = "lab@medlink.test")
    {
        static string Enc(string s) => s.All(c => c < 128) ? s : $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(s))}?=";
        static string B64(byte[] b) => string.Join("\r\n", Convert.ToBase64String(b).Chunk(76).Select(c => new string(c)));
        var sb = new StringBuilder();
        sb.Append($"Message-ID: <{m.MessageId}>\r\n");
        sb.Append("Date: ").Append(m.Date.ToUniversalTime().ToString("ddd, dd MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture)).Append(" +0000\r\n");
        sb.Append($"From: {(string.IsNullOrWhiteSpace(m.FromName) ? "" : Enc(m.FromName) + " ")}<{m.From}>\r\n");
        sb.Append($"To: <{to}>\r\n");
        sb.Append($"Subject: {Enc(m.Subject)}\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        var text = $"Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n{B64(Encoding.UTF8.GetBytes(m.Text))}\r\n";
        if (string.IsNullOrEmpty(m.AttachmentBase64)) return sb.Append(text).ToString();
        var boundary = "sbx-" + m.Uid.ToString("x8");
        var name = m.AttachmentName ?? "attachment.bin";
        sb.Append($"Content-Type: multipart/mixed; boundary=\"{boundary}\"\r\n\r\n");
        sb.Append($"--{boundary}\r\n{text}");
        // ім'я файлу за RFC 2231 (кирилиця): name*=UTF-8''%D0%...
        var param = name.All(c => c < 128 && c != '"') ? $"=\"{name}\"" : "*=UTF-8''" + Uri.EscapeDataString(name);
        sb.Append($"--{boundary}\r\nContent-Type: {m.AttachmentType ?? "application/octet-stream"}; name{param}\r\n");
        sb.Append($"Content-Disposition: attachment; filename{param}\r\nContent-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(B64(Convert.FromBase64String(m.AttachmentBase64))).Append("\r\n");
        sb.Append($"--{boundary}--\r\n");
        return sb.ToString();
    }

    private Task WriteAsync(string s, CancellationToken ct) => _net.WriteAsync(Encoding.UTF8.GetBytes(s), ct).AsTask();

    /// <summary>Рядок команди разом з літералами {n} (з відповіддю «+» для синхронізуючих літералів).</summary>
    private async Task<string?> ReadCommandAsync(CancellationToken ct)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var line = await ReadLineAsync(ct);
            if (line == null) return sb.Length == 0 ? null : sb.ToString();
            var m = System.Text.RegularExpressions.Regex.Match(line, @"\{(\d+)(\+?)\}$");
            if (!m.Success) return sb.Append(line).ToString();
            var n = int.Parse(m.Groups[1].Value);
            sb.Append(line[..m.Index]);
            if (m.Groups[2].Value != "+") await WriteAsync("+ Ready for literal data\r\n", ct);
            var buf = new byte[n];
            var read = 0;
            while (read < n)
            {
                var k = await _net.ReadAsync(buf.AsMemory(read, n - read), ct);
                if (k == 0) return null;
                read += k;
            }
            sb.Append('"').Append(Encoding.UTF8.GetString(buf).Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
        }
    }

    private async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            var k = await _net.ReadAsync(one, ct);
            if (k == 0) return bytes.Count == 0 ? null : Encoding.UTF8.GetString(bytes.ToArray());
            if (one[0] == '\n') return Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\r');
            bytes.Add(one[0]);
            if (bytes.Count > 64 * 1024) throw new IOException("IMAP: задовгий рядок команди");
        }
    }

    /// <summary>Розбір рядка: атоми, рядки в лапках (з екрануванням), списки в дужках як один токен.</summary>
    public static List<string> Tokenize(string line)
    {
        var result = new List<string>();
        var i = 0;
        while (i < line.Length)
        {
            if (line[i] == ' ') { i++; continue; }
            if (line[i] == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < line.Length && line[i] != '"')
                {
                    if (line[i] == '\\' && i + 1 < line.Length) i++;
                    sb.Append(line[i++]);
                }
                i++;
                result.Add(sb.ToString());
                continue;
            }
            var start = i;
            var depth = 0;
            while (i < line.Length && (line[i] != ' ' || depth > 0))
            {
                if (line[i] is '(' or '[') depth++;
                else if (line[i] is ')' or ']') depth--;
                i++;
            }
            result.Add(line[start..i]);
        }
        return result;
    }
}

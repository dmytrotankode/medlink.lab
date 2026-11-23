using System.Text.RegularExpressions;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;
using CoreParser = MedLink.LIS.Core.Protocols.IAnalyzerMessageParser;

namespace MedLink.LIS.Api.Services.Parsing;

public sealed class CoreAnalyzerMessageParser : IAnalyzerMessageParser
{
    public const string FallbackWarning = "Повідомлення розібрано резервним парсером сервера: основний парсер (Core.Protocols) його не розпізнав";

    private readonly AnalyzerMessageParserFallback _fallback;
    private readonly ILogger<CoreAnalyzerMessageParser> _logger;

    public CoreAnalyzerMessageParser(AnalyzerMessageParserFallback fallback, ILogger<CoreAnalyzerMessageParser> logger)
    {
        _fallback = fallback;
        _logger = logger;
    }

    public ParsedAnalyzerMessage Parse(string raw, string? protocolHint = null)
        => Parse(raw, new AnalyzerConfigDto { Protocol = string.IsNullOrWhiteSpace(protocolHint) ? "ASTM" : protocolHint! });

    public ParsedAnalyzerMessage Parse(string raw, AnalyzerConfigDto cfg)
    {
        var text = AnalyzerMessageParserFallback.Unescape(raw ?? "");
        CoreParser parser;
        AnalyzerInboundMessage core;
        try
        {
            parser = ParserFactory.ForConfig(cfg);
            core = parser.Parse(cfg, text);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Core.Protocols не розібрав повідомлення аналізатора {Code}: використано резервний парсер", cfg.Code);
            return UseFallback(text, cfg, "помилка " + ex.Message);
        }

        if (core.Kind == InboundMessageKind.Other && core.Results.Count == 0)
        {
            var fb = _fallback.Parse(text, cfg.Protocol);
            if (fb.Results.Count > 0)
            {
                _logger.LogWarning("Core.Protocols ({Kind}) не розпізнав повідомлення аналізатора {Code}, резервний парсер знайшов {Count} результат(ів)", parser.Kind, cfg.Code, fb.Results.Count);
                fb.Warnings.Insert(0, FallbackWarning);
                fb.ParserKind = "FALLBACK";
                return fb;
            }
        }
        return FromCore(core, parser.Kind, text);
    }

    private ParsedAnalyzerMessage UseFallback(string text, AnalyzerConfigDto cfg, string reason)
    {
        var fb = _fallback.Parse(text, cfg.Protocol);
        fb.Warnings.Insert(0, $"{FallbackWarning} ({reason})");
        fb.ParserKind = "FALLBACK";
        return fb;
    }

    private static ParsedAnalyzerMessage FromCore(AnalyzerInboundMessage core, string parserKind, string text)
    {
        var protocol = parserKind.StartsWith("HL7", StringComparison.OrdinalIgnoreCase) ? "HL7"
            : parserKind.StartsWith("TEXT", StringComparison.OrdinalIgnoreCase) ? "TEXT" : "ASTM";
        if (protocol == "ASTM" && Hl7Parser.LooksLikeHl7(text)) protocol = "HL7";
        var msg = new ParsedAnalyzerMessage
        {
            Protocol = protocol,
            ParserKind = parserKind,
            Kind = core.Kind switch
            {
                InboundMessageKind.Query => "Query",
                InboundMessageKind.Results => "Results",
                InboundMessageKind.Ack => "Ack",
                _ => "Other",
            },
            Barcode = string.IsNullOrEmpty(core.Barcode) ? null : core.Barcode,
            PatientId = core.Patient?.Id,
            PatientName = core.Patient == null ? null : string.Join(' ', new[] { core.Patient.LastName, core.Patient.FirstName, core.Patient.MiddleName }.Where(s => !string.IsNullOrWhiteSpace(s))),
            IsQc = core.IsQc,
        };
        if (string.IsNullOrWhiteSpace(msg.PatientName)) msg.PatientName = null;
        if (string.IsNullOrWhiteSpace(msg.PatientId)) msg.PatientId = null;
        msg.Warnings.AddRange(ChecksumWarnings(text));
        msg.Warnings.AddRange(core.Warnings);
        var body = string.IsNullOrEmpty(core.Raw) ? text : core.Raw;
        if (protocol == "HL7") body = MllpCodec.Unwrap(body);
        else if (body.IndexOfAny(new[] { AstmControl.StxChar, AstmControl.EtxChar, AstmControl.EtbChar }) >= 0) body = AstmFrameCodec.StripFraming(body);
        msg.Records.AddRange(body.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim('\0', ' ', '\x0B', '\x1C')).Where(r => r.Length > 0));
        msg.SenderName = SenderOf(msg.Records);
        foreach (var r in core.Results)
            msg.Results.Add(new ParsedResultItem
            {
                Barcode = r.Barcode, AnalyzerCode = r.AnalyzerCode, AlternateCode = r.AlternateCode, Value = r.Value, Unit = r.Unit, Flags = r.Flags,
                ReferenceText = r.ReferenceText, MeasuredAt = r.MeasuredAt,
            });
        return msg;
    }

    private static string? SenderOf(List<string> records)
    {
        var h = records.FirstOrDefault(r => r.StartsWith("H|") || r.StartsWith("MSH|"));
        if (h == null) return null;
        var f = h.Split('|');
        var s = h.StartsWith("MSH") ? $"{(f.Length > 2 ? f[2] : "")} {(f.Length > 3 ? f[3] : "")}" : (f.Length > 4 ? f[4].Replace('^', ' ') : "");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length == 0 ? null : s;
    }

    private static IEnumerable<string> ChecksumWarnings(string text)
    {
        if (!text.Contains(AstmControl.StxChar)) yield break;
        foreach (Match f in Regex.Matches(text, "\x02(\\d)(.*?)(\x03|\x17)([0-9A-Fa-f]{2})?\r?\n?", RegexOptions.Singleline))
        {
            var checksum = f.Groups[4].Value;
            if (string.IsNullOrEmpty(checksum)) continue;
            var calc = AnalyzerMessageParserFallback.AstmChecksum(f.Groups[1].Value + f.Groups[2].Value + f.Groups[3].Value);
            if (!string.Equals(calc, checksum, StringComparison.OrdinalIgnoreCase)) yield return $"Кадр {f.Groups[1].Value}: контрольна сума {checksum} ≠ обчислена {calc}";
        }
    }
}

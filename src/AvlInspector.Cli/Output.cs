using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AvlInspector.Protocol;

namespace AvlInspector.Cli;

/// <summary>Diagnostics go to stderr (and an optional log file); decoded data goes to stdout.</summary>
internal sealed class Log(TextWriter stderr, string? logFile = null)
{
    private readonly object _gate = new();

    public void Info(string message) => Write("INFO ", message, ConsoleColor.Gray);

    public void Warn(string message) => Write("WARN ", message, ConsoleColor.Yellow);

    public void Error(string message) => Write("ERROR", message, ConsoleColor.Red);

    private void Write(string level, string message, ConsoleColor color)
    {
        var line = $"{DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {level} {message}";
        lock (_gate)
        {
            var colorize = ReferenceEquals(stderr, Console.Error) && !Console.IsErrorRedirected;
            if (colorize) Console.ForegroundColor = color;
            stderr.WriteLine(line);
            if (colorize) Console.ResetColor();
            if (logFile is not null)
                File.AppendAllText(logFile, line + Environment.NewLine);
        }
    }
}

/// <summary>Formats decoded packets for humans (tree / summary) or machines (JSON lines).</summary>
internal static class Output
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string ToJson(DecodedPacket p, string? source = null, string? imei = null) => JsonSerializer.Serialize(new
    {
        receivedAt = DateTimeOffset.UtcNow,
        source,
        transport = p.Transport,
        imei = imei ?? p.Imei,
        codecId = p.CodecId,
        crcValid = p.CrcValid,
        error = p.Error,
        warnings = p.Warnings.Count > 0 ? p.Warnings : null,
        records = p.Records.Select(r => new
        {
            r.Index,
            r.Timestamp,
            r.Priority,
            r.Gps.Latitude,
            r.Gps.Longitude,
            r.Gps.Altitude,
            r.Gps.Angle,
            r.Gps.Satellites,
            r.Gps.Speed,
            r.EventIoId,
            r.GenerationType,
            io = r.IoValues.Select(v => new { v.Id, v.Size, v.Value, hex = Convert.ToHexString(v.Bytes) }),
        }),
        command = p.Command is null ? null : new { p.Command.Kind, p.Command.Text },
        hex = Convert.ToHexString(p.Bytes),
    }, Json);

    /// <summary>One line per record, e.g. for the listener console.</summary>
    public static IEnumerable<string> Summary(DecodedPacket p)
    {
        foreach (var r in p.Records)
        {
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"  #{r.Index} {r.Timestamp.UtcDateTime:yyyy-MM-dd HH:mm:ss}Z {r.Priority,-5}");
            var g = r.Gps;
            if (g.Latitude is { } lat && g.Longitude is { } lon)
                sb.Append(CultureInfo.InvariantCulture, $" {lat:0.0000000},{lon:0.0000000}");
            if (g.Altitude is { } alt) sb.Append(CultureInfo.InvariantCulture, $" alt={alt}m");
            if (g.Speed is { } spd) sb.Append(CultureInfo.InvariantCulture, $" spd={spd}km/h");
            if (g.Satellites is { } sats) sb.Append(CultureInfo.InvariantCulture, $" sats={sats}");
            if (r.EventIoId is { } ev) sb.Append(CultureInfo.InvariantCulture, $" event={ev}");
            if (r.IoValues.Count > 0)
                sb.Append(" io{").Append(string.Join(' ', r.IoValues.Select(v => $"{v.Id}={v}"))).Append('}');
            yield return sb.ToString();
        }

        if (p.Command is { } c)
            yield return $"  {c.Kind}: {c.Text}";
    }

    /// <summary>Indented tree with offsets, values and raw hex.</summary>
    public static void WriteTree(TextWriter w, DecodedPacket p)
    {
        var rows = new List<(string Label, FieldNode Node)>();
        Collect(p.Root, "", true, true, rows);
        var width = Math.Min(rows.Max(r => r.Label.Length) + 2, 60);

        foreach (var (label, node) in rows)
        {
            var range = node.Length > 0 ? $"@{node.Offset}+{node.Length}" : "";
            var hex = node.IsGroup ? "" : node.HexOf(p.Bytes);
            var mark = node.Status switch
            {
                FieldStatus.Warning => "  ! " + node.Note,
                FieldStatus.Error => "  X " + node.Note,
                _ => node.Note is { } n ? "  (" + n + ")" : "",
            };
            w.WriteLine($"{label.PadRight(width)}{node.Display,-36} {range,-9} {hex}{mark}".TrimEnd());
        }

        if (p.Error is not null)
            w.WriteLine($"\nError: {p.Error}");
    }

    private static void Collect(FieldNode node, string indent, bool last, bool isRoot, List<(string, FieldNode)> rows)
    {
        rows.Add((isRoot ? node.Name : indent + (last ? "└─ " : "├─ ") + node.Name, node));
        var childIndent = isRoot ? "" : indent + (last ? "   " : "│  ");
        for (var i = 0; i < node.Children.Count; i++)
            Collect(node.Children[i], childIndent, i == node.Children.Count - 1, false, rows);
    }
}

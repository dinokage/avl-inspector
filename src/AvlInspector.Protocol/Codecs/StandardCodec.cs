namespace AvlInspector.Protocol.Codecs;

/// <summary>
/// Codec 8, Codec 8 Extended and Codec 16 share one record structure and differ only in
/// field widths, so a single table-driven reader handles all three.
/// <code>
/// Timestamp(8) Priority(1) GPS(15) | EventID  [GenType] Total  N1 {ID V1}  N2 {ID V2}  N4 {ID V4}  N8 {ID V8}  [NX {ID Len V}]
///                         Codec 8  |   1                  1     1  1          ...
///                Codec 8 Extended  |   2                  2     2  2          ...                               2  2  2
///                        Codec 16  |   2         1        1     1  2          ...
/// </code>
/// </summary>
internal sealed record StandardCodec(
    int Id,
    int EventIdSize,
    int CountSize,
    int IoIdSize,
    bool HasGenerationType,
    bool HasVariableLengthIo)
{
    public static readonly StandardCodec Codec8 = new(0x08, 1, 1, 1, false, false);
    public static readonly StandardCodec Codec8Extended = new(0x8E, 2, 2, 2, false, true);
    public static readonly StandardCodec Codec16 = new(0x10, 2, 1, 2, true, false);

    private static readonly string[] GenerationTypes =
        ["On exit", "On entrance", "On both", "Reserved", "Hysteresis", "On change", "Eventual", "Periodical"];

    public AvlRecord Read(PacketReader r, int index)
    {
        var timestampMs = (long)r.ReadUnsigned("Timestamp", 8, ms => FormatTimestamp((long)ms));
        if (!TryFromUnixMs(timestampMs, out var timestamp))
            r.Flag(FieldStatus.Warning, "Timestamp out of range.");

        var priority = (AvlPriority)Math.Min(r.ReadUnsigned("Priority", 1, v => Format.Priority((AvlPriority)Math.Min(v, 3))), 3);
        if (priority == AvlPriority.Unknown)
            r.Flag(FieldStatus.Warning, "Priority must be 0, 1 or 2.");

        GpsFix gps;
        using (r.Group("GPS element"))
        {
            var lon = r.ReadSigned("Longitude", 4, v => Format.Degrees(v / 1e7)) / 1e7;
            if (Math.Abs(lon) > 180) r.Flag(FieldStatus.Warning, "Longitude outside ±180°.");
            var lat = r.ReadSigned("Latitude", 4, v => Format.Degrees(v / 1e7)) / 1e7;
            if (Math.Abs(lat) > 90) r.Flag(FieldStatus.Warning, "Latitude outside ±90°.");
            var alt = (int)r.ReadSigned("Altitude", 2, v => $"{Format.Number(v)} m");
            var angle = (int)r.ReadUnsigned("Angle", 2, v => $"{Format.Number(v)}°");
            var sats = (int)r.ReadUnsigned("Satellites", 1);
            var speed = (int)r.ReadUnsigned("Speed", 2, v => $"{Format.Number(v)} km/h");
            gps = new GpsFix(lat, lon, alt, angle, sats, speed);
        }

        int eventId;
        int? generationType = null;
        var values = new List<IoValue>();
        using (var io = r.Group("I/O element"))
        {
            eventId = (int)r.ReadUnsigned("Event I/O ID", EventIdSize, v => v == 0 ? "0 (not event-triggered)" : Format.Number(v));

            if (HasGenerationType)
            {
                generationType = (int)r.ReadUnsigned("Generation type", 1,
                    v => v < (ulong)GenerationTypes.Length ? $"{v} ({GenerationTypes[v]})" : Format.Number(v));
            }

            var total = (int)r.ReadUnsigned("Total I/O count", CountSize);
            var totalField = r.LastField;

            foreach (var size in new[] { 1, 2, 4, 8 })
                ReadFixedIo(r, size, values);

            if (HasVariableLengthIo)
                ReadVariableIo(r, values);

            if (values.Count != total)
            {
                totalField.Status = FieldStatus.Warning;
                totalField.Note = $"Header says {total} elements, {values.Count} were present.";
            }

            io.Node.Display = $"{values.Count} element(s)";
        }

        return new AvlRecord(index, timestamp, priority, gps, eventId, generationType, values);
    }

    private void ReadFixedIo(PacketReader r, int size, List<IoValue> values)
    {
        using var group = r.Group($"{size}-byte values");
        var count = (int)r.ReadUnsigned("Count", CountSize);
        for (var i = 0; i < count; i++)
        {
            using var element = r.Group("I/O");
            var id = (int)r.ReadUnsigned("ID", IoIdSize);
            var valueOffset = r.Position;
            var value = r.ReadUnsigned("Value", size, v => Format.IoValue(v, size));
            var bytes = r.Data.Slice(valueOffset, size).ToArray();
            values.Add(new IoValue(id, size, value, bytes));
            element.Node.Name = $"I/O {id}";
            element.Node.Display = Format.IoValue(value, size);
        }

        group.Node.Display = $"{count} element(s)";
    }

    private void ReadVariableIo(PacketReader r, List<IoValue> values)
    {
        using var group = r.Group("Variable-length values");
        var count = (int)r.ReadUnsigned("Count", 2);
        for (var i = 0; i < count; i++)
        {
            using var element = r.Group("I/O");
            var id = (int)r.ReadUnsigned("ID", 2);
            var length = (int)r.ReadUnsigned("Length", 2, v => $"{Format.Number(v)} bytes");
            var bytes = r.ReadBytes("Value", length);
            values.Add(new IoValue(id, length, null, bytes));
            element.Node.Name = $"I/O {id}";
            element.Node.Display = bytes.Length == 0 ? "(empty)" : Convert.ToHexString(bytes);
        }

        group.Node.Display = $"{count} element(s)";
    }

    private static string FormatTimestamp(long ms) =>
        TryFromUnixMs(ms, out var t) ? Format.Time(t) : $"{Format.Number(ms)} ms (invalid)";

    private static bool TryFromUnixMs(long ms, out DateTimeOffset value)
    {
        if (ms is < -62135596800000 or > 253402300799999)
        {
            value = DateTimeOffset.UnixEpoch;
            return false;
        }

        value = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        return true;
    }
}

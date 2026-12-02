namespace AvlInspector.Protocol.Codecs;

/// <summary>
/// Codec 7, used by GH series personal trackers. Fields are optional and announced by masks.
/// <code>
/// Priority+Timestamp(4: 2-bit priority, 30-bit seconds since 2007-01-01)
/// GlobalMask(1) [GPS element] [IO int8] [IO int16] [IO int32]
/// GPS element = GpsMask(1) [Lat(f32) Lon(f32)] [Alt(2)] [Angle(1)] [Speed(1)] [Sats(1)]
///               [LAC(2) CellID(2)] [SignalQuality(1)] [OperatorCode(4)]
/// </code>
/// </summary>
internal static class GhCodec
{
    public const int Id = 0x07;

    private static readonly DateTimeOffset Epoch2007 = new(2007, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] GlobalMaskBits = ["GPS element", "I/O int8", "I/O int16", "I/O int32"];

    private static readonly string[] GpsMaskBits =
        ["Coordinates", "Altitude", "Angle", "Speed", "Satellites", "Cell", "Signal quality", "Operator"];

    public static AvlRecord Read(PacketReader r, int index)
    {
        DateTimeOffset timestamp;
        AvlPriority priority;
        using (var head = r.Group("Priority & timestamp"))
        {
            var offset = r.Position;
            var raw = r.ReadUnsigned("Raw", 4, v => Format.Hex(v, 4));
            priority = (AvlPriority)(raw >> 30);
            var seconds = (long)(raw & 0x3FFF_FFFF);
            timestamp = Epoch2007.AddSeconds(seconds);
            r.Describe("Priority", offset, 4, $"{Format.Priority(priority)} (bits 31-30 = {Convert.ToString((long)(raw >> 30), 2).PadLeft(2, '0')})", raw >> 30);
            r.Describe("Timestamp", offset, 4, $"{Format.Time(timestamp)} ({Format.Number(seconds)} s since 2007-01-01)", (ulong)seconds);
            head.Node.Display = Format.Time(timestamp);
        }

        var globalMask = r.ReadUnsigned("Global mask", 1, v => Format.Flags(v, GlobalMaskBits));

        double? lat = null, lon = null, angle = null;
        int? alt = null, speed = null, sats = null;
        var values = new List<IoValue>();

        if ((globalMask & 0x01) != 0)
        {
            using var gpsGroup = r.Group("GPS element");
            var mask = r.ReadUnsigned("GPS mask", 1, v => Format.Flags(v, GpsMaskBits));

            if ((mask & 0x01) != 0)
            {
                lat = r.ReadSingle("Latitude", v => Format.Degrees(v));
                lon = r.ReadSingle("Longitude", v => Format.Degrees(v));
            }

            if ((mask & 0x02) != 0)
                alt = (int)r.ReadSigned("Altitude", 2, v => $"{Format.Number(v)} m");

            if ((mask & 0x04) != 0)
            {
                // One byte covering the full circle: degrees = raw * 360 / 256.
                var raw = r.ReadUnsigned("Angle", 1, v => $"{Format.Number(v * 360 / 256)}° (raw {Format.Number(v)})");
                angle = raw * 360.0 / 256.0;
            }

            if ((mask & 0x08) != 0)
                speed = (int)r.ReadUnsigned("Speed", 1, v => $"{Format.Number(v)} km/h");

            if ((mask & 0x10) != 0)
                sats = (int)r.ReadUnsigned("Satellites", 1);

            if ((mask & 0x20) != 0)
            {
                r.ReadUnsigned("Local area code", 2);
                r.ReadUnsigned("Cell ID", 2);
            }

            if ((mask & 0x40) != 0)
                r.ReadUnsigned("Signal quality", 1);

            if ((mask & 0x80) != 0)
                r.ReadUnsigned("Operator code", 4);
        }

        string[] ioNames = ["I/O int8", "I/O int16", "I/O int32"];
        int[] ioSizes = [1, 2, 4];
        for (var i = 0; i < 3; i++)
        {
            if ((globalMask & (1UL << (i + 1))) == 0)
                continue;

            var size = ioSizes[i];
            using var group = r.Group(ioNames[i]);
            var count = (int)r.ReadUnsigned("Count", 1);
            for (var n = 0; n < count; n++)
            {
                using var element = r.Group("I/O");
                var id = (int)r.ReadUnsigned("ID", 1);
                var valueOffset = r.Position;
                var value = r.ReadUnsigned("Value", size, v => Format.IoValue(v, size));
                values.Add(new IoValue(id, size, value, r.Data.Slice(valueOffset, size).ToArray()));
                element.Node.Name = $"I/O {id}";
                element.Node.Display = Format.IoValue(value, size);
            }

            group.Node.Display = $"{count} element(s)";
        }

        var gps = new GpsFix(lat, lon, alt, angle, sats, speed);
        return new AvlRecord(index, timestamp, priority, gps, null, null, values);
    }
}

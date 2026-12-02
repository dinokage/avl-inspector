namespace AvlInspector.Protocol;

/// <summary>How the packet reached the server.</summary>
public enum Transport
{
    Tcp,
    Udp,
}

/// <summary>AVL record priority (Codec 7 calls the third level "panic" as well).</summary>
public enum AvlPriority
{
    Low = 0,
    High = 1,
    Panic = 2,
    Unknown = 3,
}

/// <summary>GNSS fix contained in an AVL record. Codec 7 omits fields it was not asked to send.</summary>
public sealed record GpsFix(
    double? Latitude,
    double? Longitude,
    int? Altitude,
    double? Angle,
    int? Satellites,
    int? Speed)
{
    /// <summary>True when the device reported a position (0,0 means "no fix" in the Teltonika protocol).</summary>
    public bool HasPosition =>
        Latitude is { } lat && Longitude is { } lon && !(lat == 0 && lon == 0);
}

/// <summary>A single I/O element (sensor/property) value.</summary>
/// <param name="Id">AVL ID of the property.</param>
/// <param name="Size">Value size in bytes (1, 2, 4, 8, or the variable length for Codec 8 Extended).</param>
/// <param name="Value">Unsigned value for fixed-size elements up to 8 bytes; null for variable-length elements.</param>
/// <param name="Bytes">The raw value bytes.</param>
public sealed record IoValue(int Id, int Size, ulong? Value, byte[] Bytes)
{
    public override string ToString() =>
        Value is { } v ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(Bytes);
}

/// <summary>One AVL data record (position + I/O snapshot).</summary>
public sealed record AvlRecord(
    int Index,
    DateTimeOffset Timestamp,
    AvlPriority Priority,
    GpsFix Gps,
    int? EventIoId,
    int? GenerationType,
    IReadOnlyList<IoValue> IoValues);

/// <summary>Kinds of GPRS command messages (Codec 12/13/14).</summary>
public enum CommandKind
{
    Command = 0x05,
    Response = 0x06,
    NotAcknowledged = 0x11,
}

/// <summary>A Codec 12/13/14 command or response.</summary>
public sealed record CommandMessage(
    int CodecId,
    CommandKind Kind,
    string Text,
    byte[] Payload,
    DateTimeOffset? Timestamp,
    string? Imei);

/// <summary>Result of decoding one packet. Decoding never throws for malformed input:
/// inspect <see cref="Error"/> and <see cref="Warnings"/> instead.</summary>
public sealed class DecodedPacket
{
    internal DecodedPacket(Transport transport, byte[] bytes, FieldNode root)
    {
        Transport = transport;
        Bytes = bytes;
        Root = root;
    }

    public Transport Transport { get; }

    /// <summary>The raw packet bytes that were decoded.</summary>
    public byte[] Bytes { get; }

    /// <summary>Annotated field tree (always present, possibly partial when <see cref="Error"/> is set).</summary>
    public FieldNode Root { get; }

    public int? CodecId { get; internal set; }

    public IReadOnlyList<AvlRecord> Records { get; internal set; } = [];

    public CommandMessage? Command { get; internal set; }

    /// <summary>IMEI carried in the packet (UDP header, Codec 14).</summary>
    public string? Imei { get; internal set; }

    /// <summary>UDP only: packet ID echoed back in the acknowledgement.</summary>
    public ushort? UdpPacketId { get; internal set; }

    /// <summary>UDP only: AVL packet ID echoed back in the acknowledgement.</summary>
    public byte? UdpAvlPacketId { get; internal set; }

    /// <summary>TCP only: whether the CRC-16 matched the data field.</summary>
    public bool? CrcValid { get; internal set; }

    /// <summary>Set when the packet could not be fully decoded.</summary>
    public string? Error { get; internal set; }

    public List<string> Warnings { get; } = [];

    public bool Success => Error is null;
}

namespace AvlInspector.Protocol.Codecs;

/// <summary>
/// GPRS command codecs.
/// <code>
/// Codec 12: Qty1(1) Type(1) Size(4) Payload(Size) Qty2(1)
/// Codec 13: Qty1(1) Type(1) Size(4) Timestamp(4, seconds) Payload(Size-4) Qty2(1)
/// Codec 14: Qty1(1) Type(1) Size(4) IMEI(8, BCD-style hex) Payload(Size-8) Qty2(1)
/// </code>
/// Type is 0x05 for a command, 0x06 for a response and 0x11 for a Codec 14 "not acknowledged".
/// </summary>
internal static class CommandCodec
{
    public static bool Handles(int codecId) => codecId is 0x0C or 0x0D or 0x0E;

    public static CommandMessage Read(PacketReader r, int codecId)
    {
        var quantity = r.ReadUnsigned("Quantity", 1);
        var type = r.ReadUnsigned("Type", 1, v => v switch
        {
            0x05 => "0x05 (command)",
            0x06 => "0x06 (response)",
            0x11 => "0x11 (not acknowledged)",
            _ => Format.Hex(v, 1) + " (unknown)",
        });

        var size = (long)r.ReadUnsigned(codecId == 0x0C ? "Payload size" : "Size", 4, v => $"{Format.Number(v)} bytes");

        DateTimeOffset? timestamp = null;
        string? imei = null;
        var prefix = 0;

        if (codecId == 0x0D)
        {
            prefix = 4;
            var seconds = r.ReadUnsigned("Timestamp", 4, v => Format.Time(DateTimeOffset.FromUnixTimeSeconds((long)v)));
            timestamp = DateTimeOffset.FromUnixTimeSeconds((long)seconds);
        }
        else if (codecId == 0x0E)
        {
            prefix = 8;
            var raw = r.ReadBytes("IMEI", 8, b => Convert.ToHexString(b).TrimStart('0'));
            imei = Convert.ToHexString(raw).TrimStart('0');
        }

        var payloadLength = size - prefix;
        if (payloadLength < 0 || payloadLength > r.Remaining)
            throw new AvlFormatException($"Command size {size} does not fit the packet.");

        var payload = r.ReadBytes(type == 0x05 ? "Command" : "Response", (int)payloadLength, Format.TextOrHex);

        var quantityEnd = r.ReadUnsigned("Quantity (end)", 1);
        if (quantityEnd != quantity)
            r.Flag(FieldStatus.Warning, $"Does not match the leading quantity ({quantity}).");

        var kind = Enum.IsDefined(typeof(CommandKind), (int)type) ? (CommandKind)type : CommandKind.Command;
        var text = payload.All(b => b is >= 0x20 and < 0x7F or (byte)'\r' or (byte)'\n')
            ? System.Text.Encoding.ASCII.GetString(payload)
            : Convert.ToHexString(payload);

        return new CommandMessage(codecId, kind, text, payload, timestamp, imei);
    }
}

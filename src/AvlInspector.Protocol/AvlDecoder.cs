using AvlInspector.Protocol.Codecs;

namespace AvlInspector.Protocol;

/// <summary>
/// Decodes Teltonika AVL packets into typed records plus an annotated <see cref="FieldNode"/> tree.
/// <para>
/// TCP: <c>Preamble(4)=0  DataLength(4)  DataField(DataLength)  CRC16(4)</c><br/>
/// UDP: <c>Length(2)  PacketId(2)  NotUsable(1)=0x01  AvlPacketId(1)  ImeiLength(2)  IMEI  DataField</c><br/>
/// DataField: <c>CodecId(1) ...codec specific...</c>
/// </para>
/// These methods never throw on malformed input; check <see cref="DecodedPacket.Error"/>.
/// </summary>
public static class AvlDecoder
{
    /// <summary>Largest data field the decoder accepts (devices send at most a few KB).</summary>
    public const int MaxDataFieldLength = 1024 * 1024;

    public static DecodedPacket Decode(byte[] packet, Transport transport) =>
        transport == Transport.Tcp ? DecodeTcp(packet) : DecodeUdp(packet);

    /// <summary>TCP packets start with a 4-byte zero preamble; UDP packets start with a non-zero length.</summary>
    public static Transport GuessTransport(ReadOnlySpan<byte> packet) =>
        packet.Length >= 4 && packet[..4].IndexOfAnyExcept((byte)0) < 0 ? Transport.Tcp : Transport.Udp;

    public static DecodedPacket DecodeTcp(byte[] packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var root = new FieldNode("TCP packet", 0, packet.Length, isGroup: true);
        var result = new DecodedPacket(Transport.Tcp, packet, root);
        var r = new PacketReader(packet, root);

        Guard(result, () =>
        {
            var preamble = r.ReadUnsigned("Preamble", 4, v => Format.Hex(v, 4));
            if (preamble != 0)
                Warn(result, r.LastField, "Preamble should be 0x00000000.");

            var declared = r.ReadUnsigned("Data field length", 4, v => $"{Format.Number(v)} bytes");
            var lengthField = r.LastField;
            if (declared > MaxDataFieldLength)
                throw new AvlFormatException($"Data field length {declared} exceeds the {MaxDataFieldLength}-byte limit.");

            var start = r.Position;
            using (var data = r.Group("Data field"))
                ReadDataField(r, result, data.Node);

            var consumed = r.Position - start;
            if (consumed != (int)declared)
                Warn(result, lengthField, $"Declared {declared} bytes but the data field is {consumed} bytes.");

            var crc = r.ReadUnsigned("CRC-16", 4, v => Format.Hex(v, 2));
            var computed = Crc16.Compute(packet.AsSpan(start, consumed));
            result.CrcValid = crc == computed;
            if (result.CrcValid == false)
                Warn(result, r.LastField, $"CRC mismatch: computed {Format.Hex(computed, 2)}.");
            else
                r.LastField.Note = "Valid";

            TrailingBytes(r, result);
        });

        return result;
    }

    public static DecodedPacket DecodeUdp(byte[] packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var root = new FieldNode("UDP datagram", 0, packet.Length, isGroup: true);
        var result = new DecodedPacket(Transport.Udp, packet, root);
        var r = new PacketReader(packet, root);

        Guard(result, () =>
        {
            var length = r.ReadUnsigned("Length", 2, v => $"{Format.Number(v)} bytes");
            if ((int)length != packet.Length - 2)
                Warn(result, r.LastField, $"Datagram has {packet.Length - 2} bytes after this field.");

            result.UdpPacketId = (ushort)r.ReadUnsigned("Packet ID", 2, v => Format.Hex(v, 2));

            var notUsable = r.ReadUnsigned("Not usable byte", 1, v => Format.Hex(v, 1));
            if (notUsable != 0x01)
                Warn(result, r.LastField, "Expected 0x01.");

            result.UdpAvlPacketId = (byte)r.ReadUnsigned("AVL packet ID", 1, v => Format.Hex(v, 1));

            var imeiLength = (int)r.ReadUnsigned("IMEI length", 2);
            var imei = r.ReadBytes("IMEI", imeiLength, Format.TextOrHex);
            result.Imei = System.Text.Encoding.ASCII.GetString(imei);
            if (imeiLength != 15 || !imei.All(b => b is >= (byte)'0' and <= (byte)'9'))
                Warn(result, r.LastField, "IMEI should be 15 ASCII digits.");

            using (var data = r.Group("AVL data"))
                ReadDataField(r, result, data.Node);

            TrailingBytes(r, result);
        });

        return result;
    }

    private static void ReadDataField(PacketReader r, DecodedPacket result, FieldNode group)
    {
        var codecId = (int)r.ReadUnsigned("Codec ID", 1, Format.CodecName);
        result.CodecId = codecId;

        if (CommandCodec.Handles(codecId))
        {
            result.Command = CommandCodec.Read(r, codecId);
            result.Imei ??= result.Command.Imei;
            group.Display = $"{result.Command.Kind}: {result.Command.Text}";
            return;
        }

        Func<PacketReader, int, AvlRecord> readRecord = codecId switch
        {
            0x08 => StandardCodec.Codec8.Read,
            0x8E => StandardCodec.Codec8Extended.Read,
            0x10 => StandardCodec.Codec16.Read,
            GhCodec.Id => GhCodec.Read,
            _ => throw new AvlFormatException($"Unsupported codec ID {Format.Hex((ulong)codecId, 1)}."),
        };

        var records = new List<AvlRecord>();
        result.Records = records;

        var count = (int)r.ReadUnsigned("Number of records", 1);
        for (var i = 1; i <= count; i++)
        {
            using var recordGroup = r.Group($"AVL record {i}");
            var record = readRecord(r, i);
            records.Add(record);
            recordGroup.Node.Record = record;
            recordGroup.Node.Display = Format.Time(record.Timestamp);
        }

        var countEnd = (int)r.ReadUnsigned("Number of records (end)", 1);
        if (countEnd != count)
            Warn(result, r.LastField, $"Does not match the leading count ({count}).");

        group.Display = $"{Format.CodecName((ulong)codecId)}, {records.Count} record(s)";
    }

    private static void TrailingBytes(PacketReader r, DecodedPacket result)
    {
        if (r.Remaining == 0)
            return;

        var count = r.Remaining;
        r.ReadBytes("Unexpected trailing bytes", count);
        Warn(result, r.LastField, $"{count} byte(s) after the end of the packet.");
    }

    private static void Warn(DecodedPacket result, FieldNode field, string message)
    {
        field.Status = FieldStatus.Warning;
        field.Note = message;
        result.Warnings.Add($"{field.Name}: {message}");
    }

    private static void Guard(DecodedPacket result, Action decode)
    {
        try
        {
            decode();
        }
        catch (Exception ex) when (ex is AvlFormatException or ArgumentException or OverflowException)
        {
            result.Error = ex.Message;
            result.Root.Status = FieldStatus.Error;
            result.Root.Note = ex.Message;
        }
    }
}

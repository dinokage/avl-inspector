using System.Buffers.Binary;

namespace AvlInspector.Protocol;

/// <summary>Server-to-device replies defined by the protocol.</summary>
public static class AvlResponses
{
    /// <summary>TCP: reply to the IMEI handshake. 0x01 accepts the device, 0x00 rejects it.</summary>
    public static byte[] ImeiReply(bool accept) => [accept ? (byte)0x01 : (byte)0x00];

    /// <summary>TCP: number of accepted records as a 4-byte big-endian integer.
    /// If it does not match what the device sent, the device sends the data again.</summary>
    public static byte[] TcpAck(int acceptedRecords)
    {
        var reply = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(reply, acceptedRecords);
        return reply;
    }

    /// <summary>UDP: <c>Length(2)=5  PacketId(2)  NotUsable(1)=0x01  AvlPacketId(1)  AcceptedCount(1)</c>.</summary>
    public static byte[] UdpAck(ushort packetId, byte avlPacketId, int acceptedRecords)
    {
        var reply = new byte[7];
        BinaryPrimitives.WriteUInt16BigEndian(reply, 5);
        BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(2), packetId);
        reply[4] = 0x01;
        reply[5] = avlPacketId;
        reply[6] = (byte)Math.Clamp(acceptedRecords, 0, 255);
        return reply;
    }

    /// <summary>Builds a TCP Codec 12 command packet (server → device), e.g. "getinfo".</summary>
    public static byte[] Codec12Command(string command)
    {
        var text = System.Text.Encoding.ASCII.GetBytes(command);
        var data = new byte[1 + 1 + 1 + 4 + text.Length + 1];
        data[0] = 0x0C;
        data[1] = 1;
        data[2] = 0x05;
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(3), text.Length);
        text.CopyTo(data.AsSpan(7));
        data[^1] = 1;
        return WrapTcp(data);
    }

    /// <summary>Adds the TCP preamble, length and CRC around a data field.</summary>
    public static byte[] WrapTcp(ReadOnlySpan<byte> dataField)
    {
        var packet = new byte[8 + dataField.Length + 4];
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(4), dataField.Length);
        dataField.CopyTo(packet.AsSpan(8));
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(8 + dataField.Length), Crc16.Compute(dataField));
        return packet;
    }
}

using AvlInspector.Protocol;

namespace AvlInspector.Tests;

public class DecoderTests
{
    public static TheoryData<string> TcpVectors => new(Vectors.AllTcp);

    [Theory]
    [MemberData(nameof(TcpVectors))]
    public void Reference_packets_decode_cleanly_with_valid_crc(string hex)
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes(hex));

        Assert.True(packet.Success, packet.Error);
        Assert.True(packet.CrcValid);
    }

    [Theory]
    [MemberData(nameof(TcpVectors))]
    public void Field_tree_covers_every_byte_exactly_once(string hex)
    {
        var bytes = Vectors.Bytes(hex);
        var packet = AvlDecoder.DecodeTcp(bytes);

        // Top-level fields tile the packet.
        var offset = 0;
        foreach (var field in packet.Root.Children)
        {
            Assert.Equal(offset, field.Offset);
            offset += field.Length;
        }

        Assert.Equal(bytes.Length, offset);

        // Every node stays inside its parent.
        foreach (var node in packet.Root.Descendants())
            foreach (var child in node.Children)
                Assert.InRange(child.Offset + child.Length, child.Offset, node.Offset + node.Length);
    }

    [Fact]
    public void Codec8_four_record_track()
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes(Vectors.Codec8FourRecords));

        Assert.Equal(0x08, packet.CodecId);
        Assert.Equal(4, packet.Records.Count);

        var first = packet.Records[0];
        Assert.Equal(new DateTimeOffset(2007, 7, 25, 6, 46, 38, 335, TimeSpan.Zero), first.Timestamp);
        Assert.Equal(AvlPriority.Low, first.Priority);
        Assert.Equal(54.7146368, first.Gps.Latitude!.Value, 7);
        Assert.Equal(25.3032016, first.Gps.Longitude!.Value, 7);
        Assert.Equal(111, first.Gps.Altitude);
        Assert.Equal(214, first.Gps.Angle);
        Assert.Equal(4, first.Gps.Satellites);
        Assert.Equal(4, first.Gps.Speed);
        Assert.Equal([1, 21, 22, 70], first.IoValues.Select(v => v.Id));
        Assert.Equal(349UL, first.IoValues.Single(v => v.Id == 70).Value);
    }

    [Fact]
    public void Codec8_extended_reads_two_byte_ids_and_eight_byte_values()
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes(Vectors.Codec8Extended));
        var record = Assert.Single(packet.Records);

        Assert.Equal(0x8E, packet.CodecId);
        Assert.Equal(1, record.EventIoId);
        Assert.Equal(5, record.IoValues.Count);
        Assert.Equal(893700218UL, record.IoValues.Single(v => v.Id == 11).Value);
        Assert.Equal(8, record.IoValues.Single(v => v.Id == 14).Size);
    }

    [Fact]
    public void Codec16_reads_generation_type()
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes(Vectors.Codec16));

        Assert.Equal(2, packet.Records.Count);
        Assert.All(packet.Records, r =>
        {
            Assert.Equal(11, r.EventIoId);
            Assert.Equal(5, r.GenerationType); // "On change"
        });
        Assert.Equal(39UL, packet.Records[0].IoValues.Single(v => v.Id == 11).Value);
        Assert.Equal(38UL, packet.Records[1].IoValues.Single(v => v.Id == 11).Value);
    }

    [Fact]
    public void Codec7_reads_masked_gps_and_2007_epoch()
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes(Vectors.Codec7));

        Assert.Equal(2, packet.Records.Count);
        var first = packet.Records[0];
        Assert.Equal(AvlPriority.High, first.Priority);
        Assert.Equal(new DateTimeOffset(2009, 7, 27, 6, 32, 0, TimeSpan.Zero), first.Timestamp);
        Assert.Equal(54.72346, first.Gps.Latitude!.Value, 4);
        Assert.Equal(25.33788, first.Gps.Longitude!.Value, 4);
        Assert.Equal(156, first.Gps.Altitude);
        Assert.Equal(159 * 360.0 / 256.0, first.Gps.Angle);
        Assert.Null(first.EventIoId);
        Assert.Equal([1, 2, 20], first.IoValues.Select(v => v.Id));
    }

    [Fact]
    public void Codec12_command_round_trips()
    {
        var bytes = Vectors.Bytes(Vectors.Codec12GetInfo);
        var packet = AvlDecoder.DecodeTcp(bytes);

        Assert.NotNull(packet.Command);
        Assert.Equal(CommandKind.Command, packet.Command.Kind);
        Assert.Equal("getinfo", packet.Command.Text);
        Assert.Equal(bytes, AvlResponses.Codec12Command("getinfo"));
    }

    [Fact]
    public void Udp_datagram_decodes_header_and_records()
    {
        var packet = AvlDecoder.DecodeUdp(Vectors.Udp(Vectors.Codec8FourRecords));

        Assert.True(packet.Success, packet.Error);
        Assert.Empty(packet.Warnings);
        Assert.Equal("356307042441013", packet.Imei);
        Assert.Equal((ushort)0xCAFE, packet.UdpPacketId);
        Assert.Equal((byte)0x05, packet.UdpAvlPacketId);
        Assert.Equal(4, packet.Records.Count);
    }

    [Fact]
    public void Truncated_packet_reports_error_and_keeps_partial_tree()
    {
        var bytes = Vectors.Bytes(Vectors.Codec8FourRecords)[..100];
        var packet = AvlDecoder.DecodeTcp(bytes);

        Assert.False(packet.Success);
        Assert.Contains("ends early", packet.Error);
        Assert.Equal(2, packet.Records.Count); // the records before the cut are kept
        Assert.Equal(FieldStatus.Error, packet.Root.Status);

        // The exact field where the data ran out is marked.
        var marker = Assert.Single(packet.Root.Descendants(), n => n != packet.Root && n.Status == FieldStatus.Error);
        Assert.Equal("(truncated)", marker.Display);
        Assert.Equal(bytes.Length, marker.Offset + marker.Length);
    }

    [Fact]
    public void Corrupted_byte_is_caught_by_crc()
    {
        var bytes = Vectors.Bytes(Vectors.Codec8Single);
        bytes[30] ^= 0x01;
        var packet = AvlDecoder.DecodeTcp(bytes);

        Assert.True(packet.Success);
        Assert.False(packet.CrcValid);
        Assert.Contains(packet.Warnings, w => w.Contains("CRC mismatch"));
    }

    [Fact]
    public void Unsupported_codec_is_reported()
    {
        var packet = AvlDecoder.DecodeTcp(AvlResponses.WrapTcp([0x42, 0x00, 0x00]));

        Assert.False(packet.Success);
        Assert.Contains("Unsupported codec", packet.Error);
    }

    [Fact]
    public void Absurd_length_is_rejected_without_allocating()
    {
        var packet = AvlDecoder.DecodeTcp(Vectors.Bytes("00000000FFFFFFFF08"));

        Assert.False(packet.Success);
        Assert.Contains("exceeds", packet.Error);
    }

    [Fact]
    public void Transport_is_guessed_from_the_preamble()
    {
        Assert.Equal(Transport.Tcp, AvlDecoder.GuessTransport(Vectors.Bytes(Vectors.Codec8Single)));
        Assert.Equal(Transport.Udp, AvlDecoder.GuessTransport(Vectors.Udp(Vectors.Codec8Single)));
    }
}

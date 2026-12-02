using System.Text;
using AvlInspector.Protocol;

namespace AvlInspector.Tests;

public class PrimitiveTests
{
    [Fact]
    public void Crc16_matches_the_arc_check_value() =>
        Assert.Equal(0xBB3D, Crc16.Compute(Encoding.ASCII.GetBytes("123456789")));

    [Theory]
    [InlineData("00 0a FF", "000AFF")]
    [InlineData("0x00, 0x0A, 0xff", "000AFF")]
    [InlineData("00-0A-FF\n", "000AFF")]
    [InlineData("  ", "")]
    public void Hex_input_accepts_common_formats(string input, string expected) =>
        Assert.Equal(expected, HexInput.Normalize(input));

    [Theory]
    [InlineData("ABC", "Odd number")]
    [InlineData("00GG", "not a hex digit")]
    public void Hex_input_rejects_bad_input(string input, string message) =>
        Assert.Contains(message, Assert.Throws<FormatException>(() => HexInput.Normalize(input)).Message);

    [Fact]
    public void Acknowledgements_have_the_documented_layout()
    {
        Assert.Equal([0x01], AvlResponses.ImeiReply(true));
        Assert.Equal([0x00], AvlResponses.ImeiReply(false));
        Assert.Equal([0x00, 0x00, 0x00, 0x04], AvlResponses.TcpAck(4));
        Assert.Equal([0x00, 0x05, 0xCA, 0xFE, 0x01, 0xDD, 0x04], AvlResponses.UdpAck(0xCAFE, 0xDD, 4));
    }
}

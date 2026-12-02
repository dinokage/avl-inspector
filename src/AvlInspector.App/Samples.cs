using AvlInspector.Protocol;

namespace AvlInspector.App;

/// <summary>Example packets (protocol documentation examples, CRCs verified by the test suite).</summary>
internal static class Samples
{
    public sealed record Sample(string Title, string Hex);

    public const string Codec8FourRecords =
        "00000000000000A7080400000113FC208DFF000F14F650209CCA80006F00D60400040004030101150316030001460000015D" +
        "0000000113FC17610B000F14FFE0209CC580006E00C00500010004030101150316010001460000015E0000000113FC284945" +
        "000F150F00209CD200009501080400000004030101150016030001460000015D0000000113FC267C5B000F150A50209CCCC0" +
        "009300680400000004030101150016030001460000015B00040000BA48";

    public static IReadOnlyList<Sample> All { get; } =
    [
        new("Codec 8 — TCP, 4 records with GPS track", Codec8FourRecords),
        new("Codec 8 — TCP, 1 record",
            "000000000000003608010000016B40D8EA30010000000000000000000000000000000105021503010101425E0F01F10000601A014E0000000000000000010000C7CF"),
        new("Codec 8 Extended — TCP",
            "000000000000004A8E010000016B412CEE000100000000000000000000000000000000010005000100010100010011001D00010010015E2C880002000B000000003544C87A000E000000001DD7E06A00000100002994"),
        new("Codec 16 — TCP, 2 records",
            "000000000000005F10020000016BDBC7833000000000000000000000000000000000000B05040200010000030002000B00270042563A00000000016BDBC7871800000000000000000000000000000000000B05040200010000030002000B00260042563A00000200005FB3"),
        new("Codec 7 (GH) — TCP, 2 records",
            "0000000000000045070244D4FAE007DF425AE4D341CAB3FB009C9F0004170000601A02015D02010114005F44D4FB1507DF425AE4CC41CAB3D20091AE0104160000601A02015D020101140062200000AF0E"),
        new("Codec 12 — TCP, \"getinfo\" command", "000000000000000F0C010500000007676574696E666F0100004312"),
        new("Codec 8 — UDP, 4 records", Convert.ToHexString(BuildUdp(Codec8FourRecords, "356307042441013"))),
    ];

    /// <summary>Re-wraps the data field of a TCP packet into a UDP datagram.</summary>
    private static byte[] BuildUdp(string tcpHex, string imei)
    {
        var tcp = Convert.FromHexString(tcpHex);
        var data = tcp.AsSpan(8, tcp.Length - 12);
        var body = new List<byte> { 0xCA, 0xFE, 0x01, 0x05, 0x00, (byte)imei.Length };
        body.AddRange(System.Text.Encoding.ASCII.GetBytes(imei));
        body.AddRange(data.ToArray());
        return [(byte)(body.Count >> 8), (byte)body.Count, .. body];
    }

    public static Transport TransportOf(Sample sample) =>
        AvlDecoder.GuessTransport(Convert.FromHexString(sample.Hex));
}

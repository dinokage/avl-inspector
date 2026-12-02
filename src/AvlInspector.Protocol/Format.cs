using System.Globalization;
using System.Text;

namespace AvlInspector.Protocol;

/// <summary>Display formatting shared by the codecs. Always culture-invariant.</summary>
internal static class Format
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Number(ulong v) => v.ToString(Inv);

    public static string Number(long v) => v.ToString(Inv);

    public static string Hex(ulong v, int bytes) => "0x" + v.ToString("X" + (bytes * 2), Inv);

    public static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", Inv) + " UTC";

    public static string Degrees(double v) => v.ToString("0.0000000", Inv) + "°";

    public static string Priority(AvlPriority p) => p switch
    {
        AvlPriority.Low => "Low",
        AvlPriority.High => "High",
        AvlPriority.Panic => "Panic",
        _ => "Unknown",
    };

    /// <summary>Unsigned I/O value, plus the signed reading when the top bit is set.</summary>
    public static string IoValue(ulong value, int size)
    {
        if (size is < 1 or > 8)
            return Number(value);

        var shift = 64 - (8 * size);
        var signed = (long)(value << shift) >> shift;
        return signed < 0 ? $"{Number(value)} (signed {Number(signed)})" : Number(value);
    }

    /// <summary>Text if the bytes are printable ASCII, otherwise hex.</summary>
    public static string TextOrHex(byte[] bytes)
    {
        if (bytes.Length > 0 && bytes.All(b => b is >= 0x20 and < 0x7F or (byte)'\r' or (byte)'\n' or (byte)'\t'))
            return "\"" + Encoding.ASCII.GetString(bytes).Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
        return Convert.ToHexString(bytes);
    }

    public static string Flags(ulong mask, string[] names)
    {
        var set = new List<string>();
        for (var bit = 0; bit < names.Length; bit++)
            if ((mask & (1UL << bit)) != 0)
                set.Add(names[bit]);
        return $"{Hex(mask, 1)} [{(set.Count == 0 ? "none" : string.Join(", ", set))}]";
    }

    public static string CodecName(ulong id) => id switch
    {
        0x07 => "0x07 (Codec 7 / GH)",
        0x08 => "0x08 (Codec 8)",
        0x0C => "0x0C (Codec 12)",
        0x0D => "0x0D (Codec 13)",
        0x0E => "0x0E (Codec 14)",
        0x10 => "0x10 (Codec 16)",
        0x8E => "0x8E (Codec 8 Extended)",
        _ => $"{Hex(id, 1)} (unsupported)",
    };
}

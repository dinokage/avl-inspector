using System.Text;

namespace AvlInspector.Protocol;

/// <summary>Lenient hex parsing for pasted packets ("00 00 0A", "00-00-0A", "0x00 0x0A", multi-line...).</summary>
public static class HexInput
{
    /// <summary>Returns the normalised upper-case hex string (no separators).</summary>
    /// <exception cref="FormatException">Invalid character or odd number of digits.</exception>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c is '-' or ':' or ',')
                continue;

            if (c == '0' && i + 1 < text.Length && text[i + 1] is 'x' or 'X')
            {
                i++;
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
                throw new FormatException($"'{c}' at position {i + 1} is not a hex digit.");

            sb.Append(char.ToUpperInvariant(c));
        }

        if (sb.Length % 2 != 0)
            throw new FormatException($"Odd number of hex digits ({sb.Length}); every byte needs two.");

        return sb.ToString();
    }

    public static byte[] Parse(string? text) => Convert.FromHexString(Normalize(text));
}

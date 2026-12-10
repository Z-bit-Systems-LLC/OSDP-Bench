using System.Text;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// Encodes and measures text for the standard fonts.
/// </summary>
/// <remarks>
/// The standard fonts are drawn through WinAnsiEncoding, which is Windows code page 1252: Latin
/// letters with the accents of the Western European languages, and the common typographic marks.
/// The mapping is spelled out here rather than taken from <see cref="Encoding.GetEncoding(int)"/>,
/// because code page 1252 is only available on .NET once a provider has been registered for the
/// whole process, and not every platform Core runs on ships one.
/// </remarks>
internal static class PdfText
{
    /// <summary>
    /// What is drawn in place of a character the standard fonts cannot show.
    /// </summary>
    private const char Unrepresentable = '?';

    /// <summary>
    /// The width of every Courier glyph, in thousandths of the font size.
    /// </summary>
    private const int MonospaceWidth = 600;

    /// <summary>
    /// The code page 1252 characters in 0x80 to 0x9F, where it departs from Latin-1.
    /// </summary>
    private static readonly Dictionary<char, byte> WindowsSpecials = new()
    {
        ['€'] = 0x80, ['‚'] = 0x82, ['ƒ'] = 0x83, ['„'] = 0x84, ['…'] = 0x85,
        ['†'] = 0x86, ['‡'] = 0x87, ['ˆ'] = 0x88, ['‰'] = 0x89, ['Š'] = 0x8A,
        ['‹'] = 0x8B, ['Œ'] = 0x8C, ['Ž'] = 0x8E, ['‘'] = 0x91, ['’'] = 0x92,
        ['“'] = 0x93, ['”'] = 0x94, ['•'] = 0x95, ['–'] = 0x96, ['—'] = 0x97,
        ['˜'] = 0x98, ['™'] = 0x99, ['š'] = 0x9A, ['›'] = 0x9B, ['œ'] = 0x9C,
        ['ž'] = 0x9E, ['Ÿ'] = 0x9F
    };

    // Advance widths for WinAnsi codes 32 to 255, in thousandths of the font size, taken from
    // Adobe's AFM files for the standard fonts. Zero marks the five codes WinAnsi leaves undefined,
    // which Encode never produces.

    private static readonly short[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, 0,
        556, 0, 222, 556, 333, 1000, 556, 556, 333, 1000, 667, 333, 1000, 0, 611, 0,
        0, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 0, 500, 667,
        278, 333, 556, 556, 556, 556, 260, 556, 333, 737, 370, 556, 584, 333, 737, 333,
        400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834, 834, 611,
        667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278,
        722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500
    ];

    private static readonly short[] HelveticaBoldWidths =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584, 0,
        556, 0, 278, 556, 500, 1000, 556, 556, 333, 1000, 667, 333, 1000, 0, 611, 0,
        0, 278, 278, 500, 500, 350, 556, 1000, 333, 1000, 556, 333, 944, 0, 500, 667,
        278, 333, 556, 556, 556, 556, 280, 556, 333, 737, 370, 556, 584, 333, 737, 333,
        400, 584, 333, 333, 333, 611, 556, 278, 333, 333, 365, 556, 834, 834, 834, 611,
        722, 722, 722, 722, 722, 722, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278,
        722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        556, 556, 556, 556, 556, 556, 889, 556, 556, 556, 556, 556, 278, 278, 278, 278,
        611, 611, 611, 611, 611, 611, 611, 584, 611, 611, 611, 611, 611, 556, 611, 556
    ];

    /// <summary>
    /// Gets the name the PDF uses for a font.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <returns>The standard font's PostScript name.</returns>
    public static string BaseFontName(PdfFont font) => font switch
    {
        PdfFont.Bold => "Helvetica-Bold",
        PdfFont.Monospace => "Courier",
        _ => "Helvetica"
    };

    /// <summary>
    /// Reduces text to what the standard fonts can draw.
    /// </summary>
    /// <param name="text">The text, in any script.</param>
    /// <returns>
    /// The text with tabs and line breaks turned into spaces, soft hyphens removed, and every
    /// character outside code page 1252 replaced by a single question mark.
    /// </returns>
    /// <remarks>
    /// A character from beyond the Basic Multilingual Plane, such as an emoji, is one replacement
    /// rather than two, so a run of them does not read as twice as much missing text.
    /// </remarks>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is '\t' or '\r' or '\n')
            {
                builder.Append(' ');
                continue;
            }

            // Invisible unless a line breaks on it, which this layout never does.
            if (rune.Value == '­') continue;

            builder.Append(rune.IsBmp && TryGetCode((char)rune.Value, out _)
                ? (char)rune.Value
                : Unrepresentable);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Encodes text as the hexadecimal string a content stream draws.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The WinAnsi bytes of the normalized text, in hexadecimal, without delimiters.</returns>
    /// <remarks>
    /// Hexadecimal keeps the content stream ASCII and spares escaping the parentheses and
    /// backslashes a literal string would need.
    /// </remarks>
    public static string EncodeHex(string text)
    {
        string normalized = Normalize(text);
        var builder = new StringBuilder(normalized.Length * 2);

        foreach (char character in normalized)
        {
            TryGetCode(character, out byte code);
            builder.Append(code.ToString("X2"));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Measures how wide text is when drawn.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">The font it is drawn in.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <returns>The width, in points.</returns>
    public static double Measure(string text, PdfFont font, double fontSize)
    {
        int total = 0;

        foreach (char character in Normalize(text))
        {
            TryGetCode(character, out byte code);
            total += GlyphWidth(code, font);
        }

        return total * fontSize / 1000.0;
    }

    /// <summary>
    /// Shortens text to fit a width, ending it with an ellipsis when anything was cut.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">The font it is drawn in.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <param name="maximumWidth">The width it must fit, in points.</param>
    /// <returns>The text, or as much of it as fits followed by an ellipsis.</returns>
    public static string Truncate(string text, PdfFont font, double fontSize, double maximumWidth)
    {
        if (Measure(text, font, fontSize) <= maximumWidth) return text;

        const string ellipsis = "…";
        double available = maximumWidth - Measure(ellipsis, font, fontSize);
        string normalized = Normalize(text);

        int length = normalized.Length;
        while (length > 0 && Measure(normalized[..length], font, fontSize) > available)
        {
            length--;
        }

        return normalized[..length].TrimEnd() + ellipsis;
    }

    private static bool TryGetCode(char character, out byte code)
    {
        if (character is >= ' ' and <= '~' || character is >= ' ' and <= 'ÿ')
        {
            code = (byte)character;
            return true;
        }

        if (WindowsSpecials.TryGetValue(character, out code)) return true;

        code = (byte)Unrepresentable;
        return false;
    }

    private static int GlyphWidth(byte code, PdfFont font) => font switch
    {
        PdfFont.Monospace => MonospaceWidth,
        PdfFont.Bold => HelveticaBoldWidths[code - ' '],
        _ => HelveticaWidths[code - ' ']
    };
}

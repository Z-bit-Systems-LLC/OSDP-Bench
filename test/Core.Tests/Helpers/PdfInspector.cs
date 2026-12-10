using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OSDPBench.Core.Tests.Helpers;

/// <summary>
/// A piece of text a page draws.
/// </summary>
/// <param name="X">The left edge, in points from the left of the page.</param>
/// <param name="Y">The baseline, in points from the bottom of the page.</param>
/// <param name="Font">The font resource name, such as F2.</param>
/// <param name="Size">The font size.</param>
/// <param name="Color">The fill color, as the three components the content stream gives.</param>
/// <param name="Text">The decoded text.</param>
internal sealed record InspectedText(double X, double Y, string Font, double Size, string Color, string Text);

/// <summary>
/// A page read back from a PDF.
/// </summary>
/// <param name="Width">The page width, from its media box.</param>
/// <param name="Height">The page height, from its media box.</param>
/// <param name="Texts">The text the page draws, in drawing order.</param>
internal sealed record InspectedPage(double Width, double Height, IReadOnlyList<InspectedText> Texts)
{
    /// <summary>
    /// Gets the page's text, a line per baseline in drawing order.
    /// </summary>
    public string Text
    {
        get
        {
            var builder = new StringBuilder();
            double? baseline = null;

            foreach (var text in Texts)
            {
                if (baseline != null && Math.Abs(baseline.Value - text.Y) > 0.01) builder.Append('\n');
                builder.Append(text.Text);
                baseline = text.Y;
            }

            return builder.ToString();
        }
    }
}

/// <summary>
/// Reads back the PDFs Core writes, checking their structure on the way.
/// </summary>
/// <remarks>
/// Not a general PDF parser: it understands the exact shapes <c>PdfDocument</c> writes, which is
/// what lets a test assert on what a page actually draws.
/// </remarks>
internal sealed class PdfInspector
{
    private static readonly Regex TextOperator = new(
        @"BT /(?<font>F\d) (?<size>[\d.]+) Tf (?<color>[\d.]+ [\d.]+ [\d.]+) rg (?<x>-?[\d.]+) (?<y>-?[\d.]+) Td <(?<hex>[0-9A-F]*)> Tj ET",
        RegexOptions.Compiled);

    private readonly byte[] _bytes;
    private readonly string _text;
    private readonly Dictionary<int, int> _offsets = new();

    static PdfInspector()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private PdfInspector(byte[] bytes)
    {
        _bytes = bytes;
        _text = Encoding.Latin1.GetString(bytes);
    }

    /// <summary>Gets the pages, in reading order.</summary>
    public IReadOnlyList<InspectedPage> Pages { get; private set; } = [];

    /// <summary>Gets the document information dictionary, as written.</summary>
    public string Info { get; private set; } = string.Empty;

    /// <summary>Gets all the text the document draws, page after page.</summary>
    public string Text => string.Join("\n", Pages.Select(page => page.Text));

    /// <summary>
    /// Reads a PDF, throwing if its structure is not what <c>PdfDocument</c> writes.
    /// </summary>
    public static PdfInspector Read(byte[] pdf)
    {
        var inspector = new PdfInspector(pdf);
        inspector.ReadCrossReference();
        inspector.ReadPages();
        inspector.Info = inspector.ObjectBody(3);
        return inspector;
    }

    /// <summary>
    /// Decodes a UTF-16 hexadecimal string from the information dictionary.
    /// </summary>
    public string InfoString(string key)
    {
        var match = Regex.Match(Info, $@"/{key} <FEFF(?<hex>[0-9A-F]*)>");
        return match.Success
            ? Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups["hex"].Value))
            : null;
    }

    private void ReadCrossReference()
    {
        if (!_text.StartsWith("%PDF-1.4\n", StringComparison.Ordinal)) throw new FormatException("No PDF header.");
        if (!_text.EndsWith("%%EOF\n", StringComparison.Ordinal)) throw new FormatException("No end-of-file marker.");

        var startXref = Regex.Match(_text, @"startxref\n(\d+)\n%%EOF\n$");
        int xref = int.Parse(startXref.Groups[1].Value, CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(_text, xref, "xref\n", 0, 5) != 0)
        {
            throw new FormatException("startxref does not point at the cross-reference table.");
        }

        var header = Regex.Match(_text[xref..], @"^xref\n0 (\d+)\n");
        int count = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
        int entry = xref + header.Length;

        for (int number = 0; number < count; number++, entry += 20)
        {
            string line = _text.Substring(entry, 20);
            if (number == 0) continue;

            if (!Regex.IsMatch(line, @"^\d{10} 00000 n\r\n$"))
            {
                throw new FormatException($"Malformed cross-reference entry for object {number}.");
            }

            int offset = int.Parse(line[..10], CultureInfo.InvariantCulture);
            if (string.CompareOrdinal(_text, offset, $"{number} 0 obj\n", 0, $"{number} 0 obj\n".Length) != 0)
            {
                throw new FormatException($"Cross-reference entry for object {number} points elsewhere.");
            }

            _offsets[number] = offset;
        }
    }

    private void ReadPages()
    {
        string pages = ObjectBody(2);
        var kids = Regex.Matches(Regex.Match(pages, @"/Kids \[(.*?)\]").Groups[1].Value, @"(\d+) 0 R")
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));

        Pages = kids.Select(ReadPage).ToArray();
    }

    private InspectedPage ReadPage(int number)
    {
        string page = ObjectBody(number);
        var mediaBox = Regex.Match(page, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
        int contents = int.Parse(Regex.Match(page, @"/Contents (\d+) 0 R").Groups[1].Value,
            CultureInfo.InvariantCulture);

        var texts = TextOperator.Matches(ContentStream(contents)).Select(match => new InspectedText(
            Number(match.Groups["x"].Value),
            Number(match.Groups["y"].Value),
            match.Groups["font"].Value,
            Number(match.Groups["size"].Value),
            match.Groups["color"].Value,
            Encoding.GetEncoding(1252).GetString(Convert.FromHexString(match.Groups["hex"].Value)))).ToArray();

        return new InspectedPage(Number(mediaBox.Groups[1].Value), Number(mediaBox.Groups[2].Value), texts);
    }

    private string ObjectBody(int number)
    {
        int start = _offsets[number];
        int end = _text.IndexOf("\nendobj\n", start, StringComparison.Ordinal);
        return _text[start..end];
    }

    private string ContentStream(int number)
    {
        string body = ObjectBody(number);
        var dictionary = Regex.Match(body, @"<< /Length (\d+) /Filter /FlateDecode >>\nstream\n");
        int length = int.Parse(dictionary.Groups[1].Value, CultureInfo.InvariantCulture);
        int dataStart = _offsets[number] + dictionary.Index + dictionary.Length;

        if (string.CompareOrdinal(_text, dataStart + length, "\nendstream", 0, 10) != 0)
        {
            throw new FormatException($"Stream {number} is not as long as its /Length says.");
        }

        using var input = new MemoryStream(_bytes, dataStart, length);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(zlib, Encoding.ASCII);
        return reader.ReadToEnd();
    }

    private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);
}

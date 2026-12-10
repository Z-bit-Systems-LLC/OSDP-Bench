using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// A PDF document built in memory and written out as bytes.
/// </summary>
/// <remarks>
/// Only what a text report needs: pages of text, filled rectangles and lines in the standard fonts.
/// Nothing touches the file system, the installed fonts or native code, so it produces the same
/// bytes on every platform Core runs on, the browser included. The caller decides where the bytes
/// go.
/// </remarks>
internal sealed class PdfDocument
{
    // Fixed object numbers for the parts every document has; pages follow, two objects apiece.
    private const int CatalogObject = 1;
    private const int PagesObject = 2;
    private const int InfoObject = 3;
    private const int FirstFontObject = 4;
    private const int FirstPageObject = FirstFontObject + 3;

    /// <summary>
    /// The language of the text, for screen readers. The reports are written in English whatever
    /// language the application is shown in.
    /// </summary>
    private const string Language = "en-US";

    private static readonly PdfFont[] Fonts = [PdfFont.Regular, PdfFont.Bold, PdfFont.Monospace];

    private readonly List<PdfPage> _pages = [];

    /// <summary>Gets the pages added so far, in order.</summary>
    public IReadOnlyList<PdfPage> Pages => _pages;

    /// <summary>Gets or sets the document title, shown by readers in place of the file name.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets who wrote the document.</summary>
    public string? Author { get; set; }

    /// <summary>Gets or sets what the document is about.</summary>
    public string? Subject { get; set; }

    /// <summary>Gets or sets the application that created the content.</summary>
    public string? Creator { get; set; }

    /// <summary>Gets or sets when the document was created.</summary>
    public DateTimeOffset CreationDate { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// Adds a blank page at the end of the document.
    /// </summary>
    /// <param name="size">The page size.</param>
    /// <returns>The page, to draw on.</returns>
    public PdfPage AddPage(PdfPageSize size)
    {
        var page = new PdfPage(size);
        _pages.Add(page);
        return page;
    }

    /// <summary>
    /// Writes the document.
    /// </summary>
    /// <returns>The complete PDF file.</returns>
    /// <exception cref="InvalidOperationException">The document has no pages.</exception>
    public byte[] ToArray()
    {
        if (_pages.Count == 0) throw new InvalidOperationException("A PDF document needs at least one page.");

        using var output = new MemoryStream();
        int objectCount = FirstPageObject + _pages.Count * 2 - 1;
        var offsets = new long[objectCount + 1];

        // The second line's high bytes tell transfer tools the file is binary.
        WriteAscii(output, "%PDF-1.4\n");
        output.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        WriteObject(output, offsets, CatalogObject,
            $"<< /Type /Catalog /Pages {PagesObject} 0 R /Lang {LiteralString(Language)} " +
            "/ViewerPreferences << /DisplayDocTitle true >> >>");

        var kids = string.Join(' ', Enumerable.Range(0, _pages.Count).Select(index => $"{PageObject(index)} 0 R"));
        WriteObject(output, offsets, PagesObject, $"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>");

        WriteObject(output, offsets, InfoObject, InfoDictionary());

        for (int index = 0; index < Fonts.Length; index++)
        {
            WriteObject(output, offsets, FirstFontObject + index,
                $"<< /Type /Font /Subtype /Type1 /BaseFont /{PdfText.BaseFontName(Fonts[index])} " +
                "/Encoding /WinAnsiEncoding >>");
        }

        string fontResources = string.Join(' ',
            Fonts.Select((font, index) => $"/{PdfPage.FontResource(font)} {FirstFontObject + index} 0 R"));

        for (int index = 0; index < _pages.Count; index++)
        {
            var page = _pages[index];
            int pageObject = PageObject(index);

            WriteObject(output, offsets, pageObject,
                $"<< /Type /Page /Parent {PagesObject} 0 R " +
                $"/MediaBox [0 0 {Number(page.Size.Width)} {Number(page.Size.Height)}] " +
                $"/Resources << /Font << {fontResources} >> /ProcSet [/PDF /Text] >> " +
                $"/Contents {pageObject + 1} 0 R >>");

            WriteStream(output, offsets, pageObject + 1, Compress(page.Content));
        }

        long crossReference = output.Position;
        var table = new StringBuilder();
        table.Append("xref\n0 ").Append(objectCount + 1).Append('\n');
        table.Append("0000000000 65535 f\r\n");
        for (int number = 1; number <= objectCount; number++)
        {
            table.Append(offsets[number].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n\r\n");
        }

        table.Append("trailer\n<< /Size ").Append(objectCount + 1)
            .Append(" /Root ").Append(CatalogObject).Append(" 0 R /Info ").Append(InfoObject).Append(" 0 R >>\n")
            .Append("startxref\n").Append(crossReference).Append("\n%%EOF\n");
        WriteAscii(output, table.ToString());

        return output.ToArray();
    }

    private static int PageObject(int index) => FirstPageObject + index * 2;

    private string InfoDictionary()
    {
        var info = new StringBuilder("<< ");
        AppendEntry("Title", Title);
        AppendEntry("Author", Author);
        AppendEntry("Subject", Subject);
        AppendEntry("Creator", Creator);
        AppendEntry("Producer", "OSDP Bench");
        info.Append("/CreationDate ").Append(LiteralString(FormatDate(CreationDate))).Append(" >>");
        return info.ToString();

        void AppendEntry(string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            info.Append('/').Append(key).Append(' ').Append(UnicodeString(value)).Append(' ');
        }
    }

    /// <summary>
    /// Encodes a document information string as UTF-16 with a byte order mark.
    /// </summary>
    /// <remarks>
    /// Unlike the text on the page, metadata is shown by the reader in its own fonts, so a title
    /// in any script survives intact even though the page has to fall back for it.
    /// </remarks>
    private static string UnicodeString(string value) =>
        $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value))}>";

    private static string LiteralString(string value) =>
        $"({value.Replace(@"\", @"\\").Replace("(", @"\(").Replace(")", @"\)")})";

    private static string FormatDate(DateTimeOffset date)
    {
        var offset = date.Offset;
        char sign = offset < TimeSpan.Zero ? '-' : '+';
        offset = offset.Duration();

        return $"D:{date.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}" +
               $"{sign}{offset.Hours:D2}'{offset.Minutes:D2}'";
    }

    private static byte[] Compress(byte[] content)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(content);
        }

        return compressed.ToArray();
    }

    private static void WriteObject(Stream output, long[] offsets, int number, string body)
    {
        offsets[number] = output.Position;
        WriteAscii(output, $"{number} 0 obj\n{body}\nendobj\n");
    }

    private static void WriteStream(Stream output, long[] offsets, int number, byte[] data)
    {
        offsets[number] = output.Position;
        WriteAscii(output, $"{number} 0 obj\n<< /Length {data.Length} /Filter /FlateDecode >>\nstream\n");
        output.Write(data);
        WriteAscii(output, "\nendstream\nendobj\n");
    }

    private static void WriteAscii(Stream output, string text) => output.Write(Encoding.ASCII.GetBytes(text));

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

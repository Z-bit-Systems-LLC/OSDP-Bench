using System.Globalization;
using System.Text;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// One page of a <see cref="PdfDocument"/>, drawn on with coordinates measured from its top-left
/// corner.
/// </summary>
/// <remarks>
/// PDF measures from the bottom-left corner. Text flows down a page, so every layout decision is
/// easier to read top-down, and the flip happens here once.
/// </remarks>
internal sealed class PdfPage
{
    private readonly StringBuilder _content = new();

    /// <summary>
    /// Initializes a page.
    /// </summary>
    /// <param name="size">The page size.</param>
    public PdfPage(PdfPageSize size)
    {
        Size = size;
    }

    /// <summary>Gets the page size.</summary>
    public PdfPageSize Size { get; }

    /// <summary>Gets the page's drawing operators, ready to be written as its content stream.</summary>
    public byte[] Content => Encoding.ASCII.GetBytes(_content.ToString());

    /// <summary>
    /// Draws a run of text on one line.
    /// </summary>
    /// <param name="x">The left edge of the text.</param>
    /// <param name="baseline">The distance from the top of the page to the text's baseline.</param>
    /// <param name="text">The text, which is drawn as it is and never wrapped.</param>
    /// <param name="font">The font.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <param name="color">The text color.</param>
    public void DrawText(double x, double baseline, string text, PdfFont font, double fontSize, PdfColor color)
    {
        if (text.Length == 0) return;

        _content.Append("BT /").Append(FontResource(font)).Append(' ').Append(Number(fontSize)).Append(" Tf ")
            .Append(Color(color)).Append(" rg ")
            .Append(Number(x)).Append(' ').Append(Number(Size.Height - baseline)).Append(" Td <")
            .Append(PdfText.EncodeHex(text)).Append("> Tj ET\n");
    }

    /// <summary>
    /// Fills a rectangle.
    /// </summary>
    /// <param name="x">The left edge.</param>
    /// <param name="top">The distance from the top of the page to the rectangle's top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="color">The fill color.</param>
    public void FillRectangle(double x, double top, double width, double height, PdfColor color)
    {
        _content.Append(Color(color)).Append(" rg ")
            .Append(Number(x)).Append(' ').Append(Number(Size.Height - top - height)).Append(' ')
            .Append(Number(width)).Append(' ').Append(Number(height)).Append(" re f\n");
    }

    /// <summary>
    /// Draws a straight line.
    /// </summary>
    /// <param name="x1">Where the line starts, from the left edge.</param>
    /// <param name="y1">Where the line starts, from the top edge.</param>
    /// <param name="x2">Where the line ends, from the left edge.</param>
    /// <param name="y2">Where the line ends, from the top edge.</param>
    /// <param name="thickness">The line's thickness, in points.</param>
    /// <param name="color">The line color.</param>
    public void DrawLine(double x1, double y1, double x2, double y2, double thickness, PdfColor color)
    {
        _content.Append(Color(color)).Append(" RG ").Append(Number(thickness)).Append(" w ")
            .Append(Number(x1)).Append(' ').Append(Number(Size.Height - y1)).Append(" m ")
            .Append(Number(x2)).Append(' ').Append(Number(Size.Height - y2)).Append(" l S\n");
    }

    /// <summary>
    /// Gets the name a page's resources give a font.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <returns>The resource name, without its leading slash.</returns>
    public static string FontResource(PdfFont font) => font switch
    {
        PdfFont.Bold => "F2",
        PdfFont.Monospace => "F3",
        _ => "F1"
    };

    private static string Color(PdfColor color) =>
        $"{Number(color.Red)} {Number(color.Green)} {Number(color.Blue)}";

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

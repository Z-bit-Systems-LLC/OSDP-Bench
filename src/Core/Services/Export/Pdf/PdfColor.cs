namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// An RGB color, each component from 0 to 1 as the PDF expresses it.
/// </summary>
/// <param name="Red">The red component.</param>
/// <param name="Green">The green component.</param>
/// <param name="Blue">The blue component.</param>
internal readonly record struct PdfColor(double Red, double Green, double Blue)
{
    /// <summary>Gets black.</summary>
    public static PdfColor Black => new(0, 0, 0);

    /// <summary>
    /// Builds a color from 8-bit components, the form design tools give colors in.
    /// </summary>
    /// <param name="red">The red component, 0 to 255.</param>
    /// <param name="green">The green component, 0 to 255.</param>
    /// <param name="blue">The blue component, 0 to 255.</param>
    /// <returns>The color.</returns>
    public static PdfColor FromRgb(byte red, byte green, byte blue) => new(red / 255.0, green / 255.0, blue / 255.0);
}

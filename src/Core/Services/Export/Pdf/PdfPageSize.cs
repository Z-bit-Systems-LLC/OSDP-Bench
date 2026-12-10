using System.Globalization;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// The size of a PDF page, in points (1/72 inch).
/// </summary>
/// <param name="Width">The page width, in points.</param>
/// <param name="Height">The page height, in points.</param>
public readonly record struct PdfPageSize(double Width, double Height)
{
    /// <summary>
    /// The countries where Letter is the usual paper size rather than A4.
    /// </summary>
    private static readonly HashSet<string> LetterRegions = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "CA", "MX", "PR", "PH", "CL", "CO", "VE", "CR", "GT", "PA", "SV", "DO", "NI"
    };

    /// <summary>Gets the US Letter size, 8.5 by 11 inches.</summary>
    public static PdfPageSize Letter => new(612, 792);

    /// <summary>Gets the ISO A4 size, 210 by 297 millimeters.</summary>
    public static PdfPageSize A4 => new(595.28, 841.89);

    /// <summary>
    /// Picks the paper size people in a culture's country usually print on.
    /// </summary>
    /// <param name="culture">The culture.</param>
    /// <returns>Letter for the Americas countries that use it, otherwise A4.</returns>
    /// <remarks>
    /// The country is read from the culture's name rather than through <see cref="RegionInfo"/>,
    /// which needs culture data that a trimmed or invariant-globalization build, such as the
    /// browser version, may not carry.
    /// </remarks>
    public static PdfPageSize ForCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        // The first part names the language, which can collide with a country code: "ca" is
        // Catalan, not Canada.
        string region = culture.Name.Split('-').Skip(1)
            .LastOrDefault(part => part.Length == 2 && part.All(char.IsLetter)) ?? string.Empty;

        return LetterRegions.Contains(region) ? Letter : A4;
    }
}

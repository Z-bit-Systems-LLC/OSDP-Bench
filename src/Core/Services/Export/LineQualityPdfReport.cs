using System.Globalization;
using OSDP.Net.LineQuality;
using OSDPBench.Core.Services.Export.Markdown;
using OSDPBench.Core.Services.Export.Pdf;

namespace OSDPBench.Core.Services.Export;

/// <summary>
/// Renders a line quality report as a PDF, for a technician to hand over or print as the
/// commissioning record.
/// </summary>
/// <remarks>
/// <para>
/// The content is the Markdown report OSDP.Net writes for section 7 of the test procedure, laid out
/// for paper rather than restated. The two formats therefore always carry the same findings and
/// caveats, and both follow the library when it changes the report.
/// </para>
/// <para>
/// The page uses the standard PDF fonts, which need nothing installed or embedded and so render the
/// same on every platform. They cover the Western European languages. A field typed in any other
/// script, such as a location in Japanese, prints with question marks in its place, though the
/// document title keeps it intact. The Markdown report has no such limit.
/// </para>
/// </remarks>
public static class LineQualityPdfReport
{
    private const string ReportTitle = "OSDP Line Quality Test Report";

    /// <summary>
    /// How each verdict is colored where it appears on its own, so a page of results can be read
    /// at a glance.
    /// </summary>
    private static readonly Dictionary<string, PdfColor> VerdictColors = new()
    {
        ["PASS"] = PdfColor.FromRgb(25, 127, 56),
        ["MARGINAL"] = PdfColor.FromRgb(184, 112, 0),
        ["FAIL"] = PdfColor.FromRgb(194, 33, 33),
        ["UNTESTED"] = PdfColor.FromRgb(108, 117, 125)
    };

    /// <summary>
    /// Renders the report.
    /// </summary>
    /// <param name="report">The results to render.</param>
    /// <param name="metadata">Optional installation details for the header.</param>
    /// <param name="pageSize">
    /// The paper size, or null for the size usual in the current culture's country.
    /// </param>
    /// <returns>The report as a PDF file.</returns>
    /// <exception cref="ArgumentNullException">The report is null.</exception>
    public static byte[] Render(LineQualityReport report, LineQualityReportMetadata? metadata = null,
        PdfPageSize? pageSize = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        string markdown = LineQualityMarkdownReport.Render(report, metadata);
        string? location = string.IsNullOrWhiteSpace(metadata?.InstallationLocation)
            ? null
            : metadata.InstallationLocation.Trim();
        string testDate = report.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        var options = new MarkdownPdfOptions
        {
            PageSize = pageSize ?? PdfPageSize.ForCulture(CultureInfo.CurrentCulture),
            Title = location == null ? ReportTitle : $"{ReportTitle} — {location}",
            Author = string.IsNullOrWhiteSpace(metadata?.TesterName) ? null : metadata.TesterName.Trim(),
            Subject = "OSDP Line Quality Test Procedure, section 7",
            Creator = $"OSDP Bench {ApplicationVersion()}",
            FooterText = string.Join(" — ", new[] { ReportTitle, location, testDate }.OfType<string>()),
            Highlights = VerdictColors
        };

        return MarkdownPdfRenderer.Render(MarkdownReader.Read(markdown), options);
    }

    private static string ApplicationVersion() =>
        typeof(LineQualityPdfReport).Assembly.GetName().Version?.ToString(3) ?? string.Empty;
}

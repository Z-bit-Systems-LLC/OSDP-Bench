namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// The fonts a page can draw text in.
/// </summary>
/// <remarks>
/// All three are among the standard fonts every PDF reader carries, so nothing is embedded and no
/// platform has to supply a font file. That is what lets the same writer run unchanged on Windows,
/// Android, iOS and in the browser.
/// </remarks>
internal enum PdfFont
{
    /// <summary>Helvetica, for body text.</summary>
    Regular,

    /// <summary>Helvetica Bold, for headings and emphasis.</summary>
    Bold,

    /// <summary>Courier, for code and literal values.</summary>
    Monospace
}

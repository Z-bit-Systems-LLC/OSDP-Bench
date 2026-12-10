namespace OSDPBench.Core.Models;

/// <summary>
/// The file formats a line quality report can be saved in.
/// </summary>
public enum LineQualityReportFormat
{
    /// <summary>A PDF laid out for printing and handing over.</summary>
    Pdf,

    /// <summary>The Markdown text OSDP.Net writes, for editing or keeping alongside other notes.</summary>
    Markdown
}

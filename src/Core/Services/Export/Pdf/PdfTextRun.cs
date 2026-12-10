namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// A stretch of text drawn in one font and color, as part of a paragraph that may mix several.
/// </summary>
/// <param name="Text">The text. A line feed forces a line break.</param>
/// <param name="Font">The font.</param>
/// <param name="Color">The color, or null for the paragraph's own.</param>
internal sealed record PdfTextRun(string Text, PdfFont Font, PdfColor? Color = null);

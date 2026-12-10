namespace OSDPBench.Core.Services.Export.Markdown;

/// <summary>
/// What a stretch of inline text is.
/// </summary>
internal enum MarkdownInlineKind
{
    /// <summary>Plain text.</summary>
    Text,

    /// <summary>Strong emphasis, written <c>**like this**</c>.</summary>
    Strong,

    /// <summary>A code span, written <c>`like this`</c>.</summary>
    Code,

    /// <summary>A line break inside a block.</summary>
    LineBreak
}

/// <summary>
/// A stretch of inline text.
/// </summary>
/// <param name="Text">The text, with its Markdown markers removed.</param>
/// <param name="Kind">What the text is.</param>
internal readonly record struct MarkdownInline(string Text, MarkdownInlineKind Kind)
{
    /// <summary>Gets a line break.</summary>
    public static MarkdownInline LineBreak => new("\n", MarkdownInlineKind.LineBreak);
}

/// <summary>
/// What a block of a Markdown document is.
/// </summary>
internal enum MarkdownBlockKind
{
    /// <summary>A heading, written with leading <c>#</c> marks.</summary>
    Heading,

    /// <summary>A paragraph of text.</summary>
    Paragraph,

    /// <summary>One item of a bulleted list.</summary>
    ListItem,

    /// <summary>A block quote, written with leading <c>&gt;</c> marks.</summary>
    Quote,

    /// <summary>A pipe table.</summary>
    Table
}

/// <summary>
/// How a table column's cells are aligned.
/// </summary>
internal enum MarkdownAlignment
{
    /// <summary>Against the left edge.</summary>
    Left,

    /// <summary>Centered.</summary>
    Center,

    /// <summary>Against the right edge, for numbers.</summary>
    Right
}

/// <summary>
/// A pipe table.
/// </summary>
/// <param name="Alignments">How each column is aligned.</param>
/// <param name="Header">The header row's cells.</param>
/// <param name="Rows">The body rows' cells, every row as wide as the header.</param>
internal sealed record MarkdownTable(
    IReadOnlyList<MarkdownAlignment> Alignments,
    IReadOnlyList<IReadOnlyList<MarkdownInline>> Header,
    IReadOnlyList<IReadOnlyList<IReadOnlyList<MarkdownInline>>> Rows);

/// <summary>
/// A block of a Markdown document.
/// </summary>
/// <param name="Kind">What the block is.</param>
/// <param name="Inlines">The block's text; empty for a table.</param>
/// <param name="Level">The heading level, 1 to 6; zero for anything else.</param>
/// <param name="Table">The table, for a table block.</param>
internal sealed record MarkdownBlock(
    MarkdownBlockKind Kind,
    IReadOnlyList<MarkdownInline> Inlines,
    int Level = 0,
    MarkdownTable? Table = null);

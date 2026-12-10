using System.Globalization;
using OSDPBench.Core.Services.Export.Markdown;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// What to put around the content of a <see cref="MarkdownPdfRenderer"/> document.
/// </summary>
internal sealed class MarkdownPdfOptions
{
    /// <summary>Gets or sets the page size.</summary>
    public PdfPageSize PageSize { get; init; } = PdfPageSize.Letter;

    /// <summary>Gets or sets the document title, for the reader's title bar.</summary>
    public string? Title { get; init; }

    /// <summary>Gets or sets who wrote the document.</summary>
    public string? Author { get; init; }

    /// <summary>Gets or sets what the document is about.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets or sets the application that created the content.</summary>
    public string? Creator { get; init; }

    /// <summary>
    /// Gets or sets the text at the foot of every page, beside its page number, so a page that
    /// comes loose from a printed report can still be matched to it.
    /// </summary>
    public string? FooterText { get; init; }

    /// <summary>
    /// Gets or sets values that are drawn in bold and in a color of their own wherever they make
    /// up a whole table cell or end a heading, such as a pass or fail verdict.
    /// </summary>
    public IReadOnlyDictionary<string, PdfColor> Highlights { get; init; } = new Dictionary<string, PdfColor>();
}

/// <summary>
/// Lays out Markdown blocks as a paginated PDF.
/// </summary>
/// <remarks>
/// Text wraps to the page, tables size their columns to their content and repeat their header row
/// on every page they run onto, and a heading never sits alone at the foot of a page.
/// </remarks>
internal sealed class MarkdownPdfRenderer
{
    private const double SideMargin = 54;
    private const double TopMargin = 54;
    private const double BottomMargin = 66;
    private const double FooterRuleFromBottom = 46;
    private const double FooterBaselineFromBottom = 34;

    private const double BodySize = 9.5;
    private const double TableSize = 8.25;
    private const double FooterSize = 7.5;
    private const double Leading = 1.4;
    private const double TableLeading = 1.3;

    private const double CellPaddingX = 5;
    private const double CellPaddingY = 3.5;
    private const double QuotePadding = 6;
    private const double QuoteBarWidth = 2.5;
    private const double BulletIndent = 14;

    /// <summary>
    /// The room a heading needs below it for its first content, so it moves to the next page
    /// rather than end one.
    /// </summary>
    private const double KeepWithNext = 40;

    private static readonly PdfColor TextColor = PdfColor.FromRgb(33, 37, 41);
    private static readonly PdfColor MutedColor = PdfColor.FromRgb(108, 117, 125);
    private static readonly PdfColor AccentColor = PdfColor.FromRgb(31, 78, 140);
    private static readonly PdfColor RuleColor = PdfColor.FromRgb(206, 212, 218);
    private static readonly PdfColor StrongRuleColor = PdfColor.FromRgb(160, 168, 177);
    private static readonly PdfColor HeaderFill = PdfColor.FromRgb(233, 238, 245);
    private static readonly PdfColor StripeFill = PdfColor.FromRgb(248, 249, 251);
    private static readonly PdfColor QuoteFill = PdfColor.FromRgb(241, 245, 251);

    private readonly MarkdownPdfOptions _options;
    private readonly PdfDocument _document;
    private PdfPage _page;
    private double _y;
    private MarkdownBlockKind? _previous;

    private MarkdownPdfRenderer(MarkdownPdfOptions options)
    {
        _options = options;
        _document = new PdfDocument
        {
            Title = options.Title,
            Author = options.Author,
            Subject = options.Subject,
            Creator = options.Creator
        };
        _page = NewPage();
    }

    private PdfPageSize PageSize => _options.PageSize;

    private double ContentWidth => PageSize.Width - SideMargin * 2;

    private double Bottom => PageSize.Height - BottomMargin;

    /// <summary>
    /// Renders blocks as a PDF.
    /// </summary>
    /// <param name="blocks">The blocks, in order.</param>
    /// <param name="options">The page size, metadata and footer.</param>
    /// <returns>The PDF file.</returns>
    public static byte[] Render(IEnumerable<MarkdownBlock> blocks, MarkdownPdfOptions options)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(options);

        var renderer = new MarkdownPdfRenderer(options);

        foreach (var block in blocks)
        {
            renderer.RenderBlock(block);
        }

        renderer.DrawFooters();
        return renderer._document.ToArray();
    }

    private void RenderBlock(MarkdownBlock block)
    {
        // A list ends with a little more room than sits between its items.
        if (_previous == MarkdownBlockKind.ListItem && block.Kind != MarkdownBlockKind.ListItem) Advance(4);

        switch (block.Kind)
        {
            case MarkdownBlockKind.Heading:
                RenderHeading(block);
                break;
            case MarkdownBlockKind.ListItem:
                RenderListItem(block);
                break;
            case MarkdownBlockKind.Quote:
                RenderQuote(block);
                break;
            case MarkdownBlockKind.Table when block.Table != null:
                RenderTable(block.Table);
                break;
            default:
                RenderLines(Wrap(ToRuns(block.Inlines, PdfFont.Regular), BodySize, ContentWidth),
                    SideMargin, ContentWidth, MarkdownAlignment.Left, BodySize, BodySize * Leading, TextColor);
                Advance(6);
                break;
        }

        _previous = block.Kind;
    }

    private void RenderHeading(MarkdownBlock heading)
    {
        (double size, double spaceBefore) = heading.Level switch
        {
            1 => (18.0, 0.0),
            2 => (13.0, 14.0),
            3 => (10.5, 10.0),
            _ => (BodySize, 8.0)
        };

        if (_y > TopMargin) Advance(spaceBefore);

        var runs = HighlightTrailingValue(ToRuns(heading.Inlines, PdfFont.Bold));
        var lines = Wrap(runs, size, ContentWidth);
        double lineHeight = size * 1.25;

        EnsureSpace(lines.Count * lineHeight + KeepWithNext);
        RenderLines(lines, SideMargin, ContentWidth, MarkdownAlignment.Left, size, lineHeight,
            heading.Level == 1 ? AccentColor : TextColor);

        switch (heading.Level)
        {
            case 1:
                Advance(3);
                _page.DrawLine(SideMargin, _y, SideMargin + ContentWidth, _y, 1.5, AccentColor);
                Advance(12);
                break;
            case 2:
                Advance(2);
                _page.DrawLine(SideMargin, _y, SideMargin + ContentWidth, _y, 0.5, RuleColor);
                Advance(7);
                break;
            default:
                Advance(4);
                break;
        }
    }

    private void RenderListItem(MarkdownBlock item)
    {
        double lineHeight = BodySize * Leading;
        double textLeft = SideMargin + BulletIndent;
        double textWidth = ContentWidth - BulletIndent;
        var lines = Wrap(ToRuns(item.Inlines, PdfFont.Regular), BodySize, textWidth);

        EnsureSpace(lineHeight);
        _page.DrawText(SideMargin + 3, Baseline(_y, BodySize, lineHeight), "•", PdfFont.Regular, BodySize,
            MutedColor);
        RenderLines(lines, textLeft, textWidth, MarkdownAlignment.Left, BodySize, lineHeight, TextColor);
        Advance(2.5);
    }

    private void RenderQuote(MarkdownBlock quote)
    {
        double lineHeight = BodySize * Leading;
        double textLeft = SideMargin + QuoteBarWidth + QuotePadding * 1.5;
        double textWidth = ContentWidth - (textLeft - SideMargin) - QuotePadding;
        var lines = Wrap(ToRuns(quote.Inlines, PdfFont.Regular), BodySize, textWidth);

        Advance(2);
        EnsureSpace(QuotePadding + lineHeight);
        FillQuoteBand(QuotePadding);
        _y += QuotePadding;

        // Drawn a band per line so a long quote can carry on over a page break.
        RenderLines(lines, textLeft, textWidth, MarkdownAlignment.Left, BodySize, lineHeight, TextColor,
            FillQuoteBand);

        FillQuoteBand(QuotePadding);
        _y += QuotePadding;
        Advance(8);
    }

    /// <summary>
    /// Fills a band of the quote's background, with its accent bar, from the current position down.
    /// </summary>
    private void FillQuoteBand(double height)
    {
        _page.FillRectangle(SideMargin, _y, ContentWidth, height, QuoteFill);
        _page.FillRectangle(SideMargin, _y, QuoteBarWidth, height, AccentColor);
    }

    private void RenderTable(MarkdownTable table)
    {
        int columns = table.Alignments.Count;
        if (columns == 0) return;

        double lineHeight = TableSize * TableLeading;
        var header = table.Header.Select(cell => ToRuns(cell, PdfFont.Bold)).ToArray<IReadOnlyList<PdfTextRun>>();
        var rows = table.Rows.Select(row => row.Select(CellRuns).ToArray()).ToArray();
        double[] widths = ColumnWidths(header, rows, columns);

        var headerLines = WrapRow(header, widths);
        double headerHeight = RowHeight(headerLines, lineHeight);
        double firstRowHeight = rows.Length > 0 ? RowHeight(WrapRow(rows[0], widths), lineHeight) : 0;

        EnsureSpace(headerHeight + firstRowHeight);
        DrawHeader();

        for (int index = 0; index < rows.Length; index++)
        {
            var lines = WrapRow(rows[index], widths);
            double height = RowHeight(lines, lineHeight);

            if (_y + height > Bottom)
            {
                _page = NewPage();
                DrawHeader();
            }

            if (index % 2 == 1) _page.FillRectangle(SideMargin, _y, ContentWidth, height, StripeFill);
            DrawCells(lines);
            _page.DrawLine(SideMargin, _y + height, SideMargin + ContentWidth, _y + height, 0.4, RuleColor);
            _y += height;
        }

        Advance(10);
        return;

        void DrawHeader()
        {
            _page.FillRectangle(SideMargin, _y, ContentWidth, headerHeight, HeaderFill);
            DrawCells(headerLines);
            _page.DrawLine(SideMargin, _y + headerHeight, SideMargin + ContentWidth, _y + headerHeight, 0.75,
                StrongRuleColor);
            _y += headerHeight;
        }

        void DrawCells(IReadOnlyList<PdfTextLine>[] cellLines)
        {
            double x = SideMargin;
            for (int column = 0; column < columns; column++)
            {
                double top = _y + CellPaddingY;
                double width = widths[column] - CellPaddingX * 2;

                foreach (var line in cellLines[column])
                {
                    DrawLine(line, x + CellPaddingX, width, table.Alignments[column], TableSize, top, lineHeight,
                        TextColor);
                    top += lineHeight;
                }

                x += widths[column];
            }
        }
    }

    private IReadOnlyList<PdfTextLine>[] WrapRow(IReadOnlyList<PdfTextRun>[] cells, double[] widths) =>
        cells.Select((cell, column) => Wrap(cell, TableSize, widths[column] - CellPaddingX * 2)).ToArray();

    private static double RowHeight(IReadOnlyList<PdfTextLine>[] cells, double lineHeight) =>
        cells.Max(lines => lines.Count) * lineHeight + CellPaddingY * 2;

    /// <summary>
    /// Shares the page width between a table's columns.
    /// </summary>
    /// <remarks>
    /// Each column wants room for its longest cell on one line and needs room for its longest word.
    /// When every column can have what it wants, the spare width is shared in proportion, so the
    /// table spans the page. Otherwise every column gets what it needs and the rest goes to the
    /// columns that would wrap the most, which keeps narrow numeric columns intact and lets long
    /// text wrap.
    /// </remarks>
    private double[] ColumnWidths(IReadOnlyList<PdfTextRun>[] header, IReadOnlyList<PdfTextRun>[][] rows,
        int columns)
    {
        var wanted = new double[columns];
        var needed = new double[columns];

        foreach (var row in rows.Prepend(header))
        {
            for (int column = 0; column < columns; column++)
            {
                wanted[column] = Math.Max(wanted[column],
                    PdfTextWrapper.MeasureUnwrapped(row[column], TableSize) + CellPaddingX * 2);
                needed[column] = Math.Max(needed[column],
                    PdfTextWrapper.MeasureWidestWord(row[column], TableSize) + CellPaddingX * 2);
            }
        }

        double available = ContentWidth;
        double totalWanted = wanted.Sum();
        double totalNeeded = needed.Sum();

        if (totalWanted <= available)
        {
            return wanted.Select(width => width * available / totalWanted).ToArray();
        }

        if (totalNeeded >= available)
        {
            return needed.Select(width => width * available / totalNeeded).ToArray();
        }

        double spare = available - totalNeeded;
        double flexible = totalWanted - totalNeeded;
        return needed.Select((width, column) => width + (wanted[column] - width) * spare / flexible).ToArray();
    }

    private IReadOnlyList<PdfTextRun> CellRuns(IReadOnlyList<MarkdownInline> cell)
    {
        string text = string.Concat(cell.Select(inline => inline.Text)).Trim();

        return _options.Highlights.TryGetValue(text, out var color)
            ? [new PdfTextRun(text, PdfFont.Bold, color)]
            : ToRuns(cell, PdfFont.Regular);
    }

    /// <summary>
    /// Colors a highlighted value that ends a heading, such as the verdict after a baud rate.
    /// </summary>
    private List<PdfTextRun> HighlightTrailingValue(List<PdfTextRun> runs)
    {
        if (runs.Count == 0) return runs;

        var last = runs[^1];
        string text = last.Text.TrimEnd();

        foreach (var (value, color) in _options.Highlights)
        {
            if (!text.EndsWith(" " + value, StringComparison.Ordinal)) continue;

            runs[^1] = last with { Text = text[..^value.Length] };
            runs.Add(new PdfTextRun(value, PdfFont.Bold, color));
            break;
        }

        return runs;
    }

    private static List<PdfTextRun> ToRuns(IReadOnlyList<MarkdownInline> inlines, PdfFont font) =>
        inlines.Select(inline => inline.Kind switch
        {
            MarkdownInlineKind.Strong => new PdfTextRun(inline.Text, PdfFont.Bold),
            MarkdownInlineKind.Code => new PdfTextRun(inline.Text, PdfFont.Monospace),
            _ => new PdfTextRun(inline.Text, font)
        }).ToList();

    private static IReadOnlyList<PdfTextLine> Wrap(IEnumerable<PdfTextRun> runs, double fontSize, double width) =>
        PdfTextWrapper.Wrap(runs, fontSize, width);

    /// <summary>
    /// Draws wrapped lines down the page, moving to a new page whenever the next line does not fit.
    /// </summary>
    private void RenderLines(IReadOnlyList<PdfTextLine> lines, double x, double width, MarkdownAlignment alignment,
        double fontSize, double lineHeight, PdfColor color, Action<double>? background = null)
    {
        foreach (var line in lines)
        {
            EnsureSpace(lineHeight);
            background?.Invoke(lineHeight);
            DrawLine(line, x, width, alignment, fontSize, _y, lineHeight, color);
            _y += lineHeight;
        }
    }

    private void DrawLine(PdfTextLine line, double x, double width, MarkdownAlignment alignment, double fontSize,
        double top, double lineHeight, PdfColor color)
    {
        double start = alignment switch
        {
            MarkdownAlignment.Right => x + width - line.Width,
            MarkdownAlignment.Center => x + (width - line.Width) / 2,
            _ => x
        };

        double baseline = Baseline(top, fontSize, lineHeight);
        foreach (var segment in line.Segments)
        {
            _page.DrawText(start + segment.Offset, baseline, segment.Text, segment.Font, fontSize,
                segment.Color ?? color);
        }
    }

    /// <summary>
    /// Places a baseline so the text sits centered in its line, allowing for descenders.
    /// </summary>
    private static double Baseline(double top, double fontSize, double lineHeight) =>
        top + (lineHeight - fontSize) / 2 + fontSize * 0.78;

    private void DrawFooters()
    {
        int count = _document.Pages.Count;

        for (int index = 0; index < count; index++)
        {
            var page = _document.Pages[index];
            double rule = PageSize.Height - FooterRuleFromBottom;
            double baseline = PageSize.Height - FooterBaselineFromBottom;

            page.DrawLine(SideMargin, rule, SideMargin + ContentWidth, rule, 0.5, RuleColor);

            string pageNumber = string.Format(CultureInfo.InvariantCulture, "Page {0} of {1}", index + 1, count);
            double numberWidth = PdfText.Measure(pageNumber, PdfFont.Regular, FooterSize);
            page.DrawText(SideMargin + ContentWidth - numberWidth, baseline, pageNumber, PdfFont.Regular, FooterSize,
                MutedColor);

            if (string.IsNullOrWhiteSpace(_options.FooterText)) continue;

            string footer = PdfText.Truncate(_options.FooterText, PdfFont.Regular, FooterSize,
                ContentWidth - numberWidth - 24);
            page.DrawText(SideMargin, baseline, footer, PdfFont.Regular, FooterSize, MutedColor);
        }
    }

    private void EnsureSpace(double height)
    {
        // Content taller than a whole page is drawn anyway rather than chasing it from page to page.
        if (_y + height > Bottom && _y > TopMargin) _page = NewPage();
    }

    private void Advance(double height) => _y = Math.Min(_y + height, Bottom);

    private PdfPage NewPage()
    {
        _y = TopMargin;
        return _document.AddPage(PageSize);
    }
}

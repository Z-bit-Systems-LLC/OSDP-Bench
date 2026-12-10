using System.Text;

namespace OSDPBench.Core.Services.Export.Markdown;

/// <summary>
/// Reads the subset of Markdown that generated reports are written in.
/// </summary>
/// <remarks>
/// <para>
/// Covers headings, paragraphs, bulleted lists, block quotes, pipe tables, strong emphasis and code
/// spans: everything the line quality report uses. Anything else reads as plain text, which keeps a
/// technician's free-form notes intact rather than guessing at what they meant.
/// </para>
/// <para>
/// One departure from CommonMark: a line break inside a paragraph is kept rather than folded into
/// a space. Generated text puts each paragraph on one line, so only typed notes are affected, and
/// there the line breaks are what the technician meant.
/// </para>
/// </remarks>
internal static class MarkdownReader
{
    /// <summary>
    /// Reads a document.
    /// </summary>
    /// <param name="markdown">The Markdown.</param>
    /// <returns>The document's blocks, in order.</returns>
    public static IReadOnlyList<MarkdownBlock> Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        string[] lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var blocks = new List<MarkdownBlock>();
        int index = 0;

        while (index < lines.Length)
        {
            string line = lines[index].Trim();

            if (line.Length == 0)
            {
                index++;
            }
            else if (TryReadHeading(line, out var heading))
            {
                blocks.Add(heading);
                index++;
            }
            else if (StartsTable(lines, index))
            {
                blocks.Add(ReadTable(lines, ref index));
            }
            else if (IsQuote(line))
            {
                blocks.Add(ReadQuote(lines, ref index));
            }
            else if (IsListItem(line))
            {
                blocks.Add(ReadContinuedBlock(MarkdownBlockKind.ListItem, line[2..], lines, ref index));
            }
            else
            {
                blocks.Add(ReadContinuedBlock(MarkdownBlockKind.Paragraph, line, lines, ref index));
            }
        }

        return blocks;
    }

    /// <summary>
    /// Reads inline text.
    /// </summary>
    /// <param name="text">The text, on one line.</param>
    /// <returns>The text split into plain, strong and code stretches.</returns>
    /// <remarks>
    /// A marker without a partner is text: "5 ** 2" stays as written rather than turning the rest of
    /// the line bold.
    /// </remarks>
    public static IReadOnlyList<MarkdownInline> ReadInlines(string text)
    {
        var inlines = new List<MarkdownInline>();
        var buffer = new StringBuilder();
        bool isStrong = false;
        int index = 0;

        while (index < text.Length)
        {
            char character = text[index];

            if (character == '\\' && index + 1 < text.Length && IsEscapable(text[index + 1]))
            {
                buffer.Append(text[index + 1]);
                index += 2;
                continue;
            }

            if (character == '`' && TryReadCodeSpan(text, index, out string code, out int codeEnd))
            {
                Flush();
                inlines.Add(new MarkdownInline(code, MarkdownInlineKind.Code));
                index = codeEnd;
                continue;
            }

            if (character == '*' && index + 1 < text.Length && text[index + 1] == '*' &&
                (isStrong || text.IndexOf("**", index + 2, StringComparison.Ordinal) > index + 2))
            {
                Flush();
                isStrong = !isStrong;
                index += 2;
                continue;
            }

            buffer.Append(character);
            index++;
        }

        Flush();
        return inlines;

        void Flush()
        {
            if (buffer.Length == 0) return;

            inlines.Add(new MarkdownInline(buffer.ToString(),
                isStrong ? MarkdownInlineKind.Strong : MarkdownInlineKind.Text));
            buffer.Clear();
        }
    }

    /// <summary>
    /// Gets whether a backslash before a character makes it literal, which CommonMark allows for
    /// ASCII punctuation only, so a Windows path keeps its backslashes.
    /// </summary>
    private static bool IsEscapable(char character) =>
        character < 128 && (char.IsPunctuation(character) || char.IsSymbol(character));

    private static bool TryReadHeading(string line, out MarkdownBlock heading)
    {
        int level = 0;
        while (level < line.Length && line[level] == '#') level++;

        if (level is < 1 or > 6 || (level < line.Length && line[level] != ' '))
        {
            heading = null!;
            return false;
        }

        // A closing run of # marks is decoration, not part of the title.
        string title = line[level..].Trim().TrimEnd('#').TrimEnd();
        heading = new MarkdownBlock(MarkdownBlockKind.Heading, ReadInlines(title), level);
        return true;
    }

    private static bool IsQuote(string line) => line.StartsWith('>');

    private static bool IsListItem(string line) => line is ['-' or '*' or '+', ' ', ..];

    private static bool StartsTable(string[] lines, int index) =>
        lines[index].TrimStart().StartsWith('|') &&
        index + 1 < lines.Length &&
        TryReadAlignments(lines[index + 1].Trim(), out _);

    /// <summary>
    /// Reads a paragraph or list item, with any following lines that continue it.
    /// </summary>
    private static MarkdownBlock ReadContinuedBlock(MarkdownBlockKind kind, string firstLine, string[] lines,
        ref int index)
    {
        var inlines = new List<MarkdownInline>(ReadInlines(firstLine));
        index++;

        while (index < lines.Length && ContinuesBlock(lines, index))
        {
            inlines.Add(MarkdownInline.LineBreak);
            inlines.AddRange(ReadInlines(lines[index].Trim()));
            index++;
        }

        return new MarkdownBlock(kind, inlines);
    }

    private static bool ContinuesBlock(string[] lines, int index)
    {
        string line = lines[index].Trim();

        return line.Length > 0 &&
               !TryReadHeading(line, out _) &&
               !IsQuote(line) &&
               !IsListItem(line) &&
               !StartsTable(lines, index);
    }

    private static MarkdownBlock ReadQuote(string[] lines, ref int index)
    {
        var inlines = new List<MarkdownInline>();

        while (index < lines.Length && IsQuote(lines[index].Trim()))
        {
            string content = lines[index].Trim()[1..];
            if (content.StartsWith(' ')) content = content[1..];

            if (inlines.Count > 0) inlines.Add(MarkdownInline.LineBreak);
            inlines.AddRange(ReadInlines(content.Trim()));
            index++;
        }

        return new MarkdownBlock(MarkdownBlockKind.Quote, inlines);
    }

    private static MarkdownBlock ReadTable(string[] lines, ref int index)
    {
        var header = SplitCells(lines[index]);
        TryReadAlignments(lines[index + 1].Trim(), out var alignments);
        index += 2;

        int columns = header.Count;
        var rows = new List<IReadOnlyList<IReadOnlyList<MarkdownInline>>>();

        while (index < lines.Length && lines[index].TrimStart().StartsWith('|'))
        {
            rows.Add(Fit(SplitCells(lines[index])));
            index++;
        }

        var fittedAlignments = Enumerable.Range(0, columns)
            .Select(column => column < alignments.Count ? alignments[column] : MarkdownAlignment.Left)
            .ToArray();

        return new MarkdownBlock(MarkdownBlockKind.Table, [], Table: new MarkdownTable(
            fittedAlignments,
            header.Select(ReadInlines).ToArray(),
            rows));

        // A row with a stray pipe in a value, or one cell short, still lines up under the header.
        IReadOnlyList<IReadOnlyList<MarkdownInline>> Fit(IReadOnlyList<string> cells) =>
            Enumerable.Range(0, columns)
                .Select(column => column < cells.Count ? ReadInlines(cells[column]) : [])
                .ToArray();
    }

    private static bool TryReadAlignments(string line, out IReadOnlyList<MarkdownAlignment> alignments)
    {
        alignments = [];
        if (!line.StartsWith('|')) return false;

        var cells = SplitCells(line);
        if (cells.Count == 0) return false;

        var result = new List<MarkdownAlignment>();
        foreach (string cell in cells)
        {
            string marker = cell.Trim();
            if (marker.Length == 0 || marker.Trim(':').Length == 0 || marker.Trim(':').Any(dash => dash != '-'))
            {
                return false;
            }

            bool left = marker.StartsWith(':');
            bool right = marker.EndsWith(':');
            result.Add(left && right ? MarkdownAlignment.Center : right ? MarkdownAlignment.Right : MarkdownAlignment.Left);
        }

        alignments = result;
        return true;
    }

    /// <summary>
    /// Splits a table row at its unescaped pipes, leaving escapes for the inline reader.
    /// </summary>
    private static List<string> SplitCells(string row)
    {
        string trimmed = row.Trim();
        if (trimmed.StartsWith('|')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('|') && !trimmed.EndsWith(@"\|")) trimmed = trimmed[..^1];

        var cells = new List<string>();
        var cell = new StringBuilder();

        for (int index = 0; index < trimmed.Length; index++)
        {
            char character = trimmed[index];

            if (character == '\\' && index + 1 < trimmed.Length && trimmed[index + 1] == '|')
            {
                cell.Append(@"\|");
                index++;
            }
            else if (character == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(character);
            }
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    private static bool TryReadCodeSpan(string text, int start, out string code, out int end)
    {
        int fence = 0;
        while (start + fence < text.Length && text[start + fence] == '`') fence++;

        string marker = new('`', fence);
        int search = start + fence;

        while (search < text.Length)
        {
            int close = text.IndexOf(marker, search, StringComparison.Ordinal);
            if (close < 0) break;

            // The closing run must be exactly as long as the opening one.
            int closeLength = 0;
            while (close + closeLength < text.Length && text[close + closeLength] == '`') closeLength++;

            if (closeLength == fence)
            {
                code = text[(start + fence)..close];
                if (code.Length > 2 && code.StartsWith(' ') && code.EndsWith(' ')) code = code[1..^1];
                end = close + fence;
                return true;
            }

            search = close + closeLength;
        }

        code = string.Empty;
        end = start;
        return false;
    }
}

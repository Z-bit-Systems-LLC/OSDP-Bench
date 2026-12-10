using System.Text;

namespace OSDPBench.Core.Services.Export.Pdf;

/// <summary>
/// A part of a wrapped line drawn in one font and color.
/// </summary>
/// <param name="Text">The text.</param>
/// <param name="Font">The font.</param>
/// <param name="Color">The color, or null for the paragraph's own.</param>
/// <param name="Offset">How far from the start of the line the part begins, in points.</param>
internal sealed record PdfLineSegment(string Text, PdfFont Font, PdfColor? Color, double Offset);

/// <summary>
/// One line of wrapped text.
/// </summary>
/// <param name="Segments">The parts of the line, left to right.</param>
/// <param name="Width">The width of the line's text, in points.</param>
internal sealed record PdfTextLine(IReadOnlyList<PdfLineSegment> Segments, double Width);

/// <summary>
/// Breaks text into lines that fit a width.
/// </summary>
/// <remarks>
/// Lines break at spaces. A word wider than the whole line, such as a long path or serial number,
/// is broken between characters rather than left to run off the page. Words are measured across
/// runs, so emphasis that starts or ends inside a word never opens a break there.
/// </remarks>
internal sealed class PdfTextWrapper
{
    private readonly double _fontSize;
    private readonly double _maximumWidth;
    private readonly bool _breakLongWords;
    private readonly List<PdfTextLine> _lines = [];
    private readonly List<PdfLineSegment> _segments = [];
    private readonly List<PdfTextRun> _word = [];
    private double _lineWidth;
    private PdfTextRun? _pendingSpace;

    private PdfTextWrapper(double fontSize, double maximumWidth, bool breakLongWords)
    {
        _fontSize = fontSize;
        _maximumWidth = maximumWidth;
        _breakLongWords = breakLongWords;
    }

    /// <summary>
    /// Wraps runs of text into lines.
    /// </summary>
    /// <param name="runs">The text, in order.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <param name="maximumWidth">The widest a line may be, in points.</param>
    /// <returns>The lines, at least one even for empty text.</returns>
    public static IReadOnlyList<PdfTextLine> Wrap(IEnumerable<PdfTextRun> runs, double fontSize, double maximumWidth) =>
        Layout(runs, fontSize, maximumWidth, breakLongWords: true);

    /// <summary>
    /// Measures the widest single line text would need if it were never wrapped.
    /// </summary>
    /// <param name="runs">The text, in order.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <returns>The width, in points.</returns>
    public static double MeasureUnwrapped(IEnumerable<PdfTextRun> runs, double fontSize) =>
        Layout(runs, fontSize, double.PositiveInfinity, breakLongWords: true).Max(line => line.Width);

    /// <summary>
    /// Measures the widest word in text, which is the narrowest it can be wrapped without
    /// breaking a word.
    /// </summary>
    /// <param name="runs">The text, in order.</param>
    /// <param name="fontSize">The font size, in points.</param>
    /// <returns>The width, in points.</returns>
    /// <remarks>Laid out with no room at all, every word lands on a line of its own.</remarks>
    public static double MeasureWidestWord(IEnumerable<PdfTextRun> runs, double fontSize) =>
        Layout(runs, fontSize, 0, breakLongWords: false).Max(line => line.Width);

    private static IReadOnlyList<PdfTextLine> Layout(IEnumerable<PdfTextRun> runs, double fontSize,
        double maximumWidth, bool breakLongWords)
    {
        var wrapper = new PdfTextWrapper(fontSize, maximumWidth, breakLongWords);

        foreach (var run in runs)
        {
            wrapper.Add(run);
        }

        wrapper.FlushWord();
        if (wrapper._segments.Count > 0 || wrapper._lines.Count == 0) wrapper.CompleteLine();

        return wrapper._lines;
    }

    private void Add(PdfTextRun run)
    {
        var piece = new StringBuilder();

        foreach (char character in run.Text)
        {
            if (character is ' ' or '\t' or '\r' or '\n')
            {
                AddPiece(run, piece);
                FlushWord();

                if (character == '\n')
                {
                    CompleteLine();
                    _pendingSpace = null;
                }
                else if (_segments.Count > 0)
                {
                    _pendingSpace = run;
                }

                continue;
            }

            piece.Append(character);
        }

        AddPiece(run, piece);
    }

    private void AddPiece(PdfTextRun run, StringBuilder piece)
    {
        if (piece.Length == 0) return;

        _word.Add(run with { Text = piece.ToString() });
        piece.Clear();
    }

    private void FlushWord()
    {
        if (_word.Count == 0) return;

        double wordWidth = _word.Sum(Measure);
        double spaceWidth = _pendingSpace != null && _segments.Count > 0
            ? PdfText.Measure(" ", _pendingSpace.Font, _fontSize)
            : 0;

        if (_segments.Count > 0 && _lineWidth + spaceWidth + wordWidth > _maximumWidth)
        {
            CompleteLine();
            spaceWidth = 0;
        }

        if (spaceWidth > 0 && _pendingSpace != null)
        {
            Append(_pendingSpace with { Text = " " });
        }

        if (_breakLongWords && _segments.Count == 0 && wordWidth > _maximumWidth)
        {
            AppendBrokenWord();
        }
        else
        {
            foreach (var piece in _word)
            {
                Append(piece);
            }
        }

        _word.Clear();
        _pendingSpace = null;
    }

    /// <summary>
    /// Lays out a word too wide for any line, a character at a time.
    /// </summary>
    private void AppendBrokenWord()
    {
        foreach (var piece in _word)
        {
            foreach (var rune in piece.Text.EnumerateRunes())
            {
                var character = piece with { Text = rune.ToString() };
                if (_segments.Count > 0 && _lineWidth + Measure(character) > _maximumWidth)
                {
                    CompleteLine();
                }

                Append(character);
            }
        }
    }

    private void Append(PdfTextRun run)
    {
        double width = Measure(run);

        if (_segments.Count > 0 && _segments[^1] is var last && last.Font == run.Font && last.Color == run.Color)
        {
            _segments[^1] = last with { Text = last.Text + run.Text };
        }
        else
        {
            _segments.Add(new PdfLineSegment(run.Text, run.Font, run.Color, _lineWidth));
        }

        _lineWidth += width;
    }

    private void CompleteLine()
    {
        _lines.Add(new PdfTextLine(_segments.ToArray(), _lineWidth));
        _segments.Clear();
        _lineWidth = 0;
    }

    private double Measure(PdfTextRun run) => PdfText.Measure(run.Text, run.Font, _fontSize);
}

using System.Linq;
using NUnit.Framework;
using OSDPBench.Core.Services.Export.Pdf;

namespace OSDPBench.Core.Tests.Services.Export.Pdf;

[TestFixture(TestOf = typeof(PdfTextWrapper))]
public class PdfTextWrapperTests
{
    private const double FontSize = 10;

    private static string LineText(PdfTextLine line) => string.Concat(line.Segments.Select(segment => segment.Text));

    [Test]
    public void Wrap_BreaksBetweenWordsToFitTheWidth()
    {
        const string text = "A pass bounds the loss rate below the detection limit; it does not prove that loss is zero.";

        var lines = PdfTextWrapper.Wrap([new PdfTextRun(text, PdfFont.Regular)], FontSize, 120);

        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Count.GreaterThan(1));
            Assert.That(lines.All(line => line.Width <= 120), Is.True);
            Assert.That(string.Join(" ", lines.Select(LineText)), Is.EqualTo(text));
        });
    }

    [Test]
    public void Wrap_BreaksAWordTooWideForAnyLineBetweenCharacters()
    {
        string serial = new('8', 40);

        var lines = PdfTextWrapper.Wrap([new PdfTextRun(serial, PdfFont.Regular)], FontSize, 50);

        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Count.GreaterThan(1));
            Assert.That(lines.All(line => line.Width <= 50), Is.True);
            Assert.That(string.Concat(lines.Select(LineText)), Is.EqualTo(serial));
        });
    }

    [Test]
    public void Wrap_NeverBreaksAWordWhereItsEmphasisChanges()
    {
        PdfTextRun[] runs =
        [
            new("one two (", PdfFont.Regular), new("bold", PdfFont.Bold), new(") three", PdfFont.Regular)
        ];
        double upToTheWord = PdfText.Measure("one two (", PdfFont.Regular, FontSize) +
                             PdfText.Measure("bo", PdfFont.Bold, FontSize);

        var lines = PdfTextWrapper.Wrap(runs, FontSize, upToTheWord).Select(LineText).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(lines[0], Is.EqualTo("one two"));
            Assert.That(lines[1], Does.StartWith("(bold)"));
        });
    }

    [Test]
    public void Wrap_KeepsEachRunsFontAndPlacesItAfterTheLast()
    {
        var line = PdfTextWrapper.Wrap(
            [new PdfTextRun("Profile: ", PdfFont.Bold), new PdfTextRun("Screening", PdfFont.Regular)],
            FontSize, 500).Single();

        Assert.Multiple(() =>
        {
            Assert.That(line.Segments.Select(segment => segment.Font), Is.EqualTo(new[] { PdfFont.Bold, PdfFont.Regular }));
            Assert.That(line.Segments[1].Offset,
                Is.EqualTo(PdfText.Measure("Profile: ", PdfFont.Bold, FontSize)).Within(0.001));
        });
    }

    [Test]
    public void Wrap_StartsANewLineAtEveryLineFeed()
    {
        var lines = PdfTextWrapper.Wrap([new PdfTextRun("first\n\nthird\n", PdfFont.Regular)], FontSize, 500);

        Assert.That(lines.Select(LineText), Is.EqualTo(new[] { "first", "", "third" }));
    }

    [Test]
    public void Wrap_ProducesOneEmptyLineForNoText()
    {
        var lines = PdfTextWrapper.Wrap([], FontSize, 500);

        Assert.That(lines.Single().Segments, Is.Empty);
    }

    [Test]
    public void Measures_GiveTheWholeLineAndTheWidestWord()
    {
        PdfTextRun[] runs = [new("a bb cccc", PdfFont.Regular)];

        Assert.Multiple(() =>
        {
            Assert.That(PdfTextWrapper.MeasureUnwrapped(runs, FontSize),
                Is.EqualTo(PdfText.Measure("a bb cccc", PdfFont.Regular, FontSize)).Within(0.001));
            Assert.That(PdfTextWrapper.MeasureWidestWord(runs, FontSize),
                Is.EqualTo(PdfText.Measure("cccc", PdfFont.Regular, FontSize)).Within(0.001));
        });
    }
}

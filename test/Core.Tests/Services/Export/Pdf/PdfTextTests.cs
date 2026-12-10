using System.Linq;
using NUnit.Framework;
using OSDPBench.Core.Services.Export.Pdf;

namespace OSDPBench.Core.Tests.Services.Export.Pdf;

[TestFixture(TestOf = typeof(PdfText))]
public class PdfTextTests
{
    [Test]
    public void Measure_UsesEachFontsOwnWidths()
    {
        Assert.Multiple(() =>
        {
            // H 722, e 556, l 222, l 222, o 556 in Helvetica; 722, 556, 278, 278, 611 in the bold cut.
            Assert.That(PdfText.Measure("Hello", PdfFont.Regular, 10), Is.EqualTo(22.78).Within(0.001));
            Assert.That(PdfText.Measure("Hello", PdfFont.Bold, 10), Is.EqualTo(24.45).Within(0.001));
            Assert.That(PdfText.Measure("Hello", PdfFont.Monospace, 10), Is.EqualTo(30.0).Within(0.001));
        });
    }

    [Test]
    public void Normalize_KeepsWesternEuropeanTextAsTyped()
    {
        const string text = "Café — Größe 5 € « déjà vu » Ñandú";

        Assert.That(PdfText.Normalize(text), Is.EqualTo(text));
    }

    [Test]
    public void Normalize_ReplacesEachCharacterTheFontsCannotShowWithOneQuestionMark()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PdfText.Normalize("東京 Panel 3"), Is.EqualTo("?? Panel 3"));

            // An emoji is two UTF-16 code units but one character, so one replacement.
            Assert.That(PdfText.Normalize("OK \U0001F44D"), Is.EqualTo("OK ?"));
        });
    }

    [Test]
    public void Normalize_TurnsLayoutCharactersIntoSpacesAndDropsSoftHyphens()
    {
        Assert.That(PdfText.Normalize("a\tb\nc­d"), Is.EqualTo("a b cd"));
    }

    [Test]
    public void EncodeHex_UsesTheWindowsCodesForTypographicMarks()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PdfText.EncodeHex("A é"), Is.EqualTo("4120E9"));
            Assert.That(PdfText.EncodeHex("—•€"), Is.EqualTo("979580"));
        });
    }

    [Test]
    public void Truncate_LeavesTextThatFitsAndEllipsizesTextThatDoesNot()
    {
        const string text = "OSDP Line Quality Test Report — Building A, Level 2, Door 7";

        string shortened = PdfText.Truncate(text, PdfFont.Regular, 8, 100);

        Assert.Multiple(() =>
        {
            Assert.That(PdfText.Truncate("Short", PdfFont.Regular, 8, 100), Is.EqualTo("Short"));
            Assert.That(shortened, Does.EndWith("…"));
            Assert.That(text, Does.StartWith(shortened.TrimEnd('…')));
            Assert.That(PdfText.Measure(shortened, PdfFont.Regular, 8), Is.LessThanOrEqualTo(100));
        });
    }

    [Test]
    public void Measure_CountsAReplacedCharacterAsAQuestionMark()
    {
        Assert.That(PdfText.Measure("東", PdfFont.Regular, 10),
            Is.EqualTo(PdfText.Measure("?", PdfFont.Regular, 10)));
    }

    [Test]
    public void EncodeHex_NeverProducesACodeTheFontsLeaveUndefined()
    {
        string every = new(Enumerable.Range(0, 0x3000).Select(code => (char)code)
            .Where(character => !char.IsSurrogate(character)).ToArray());

        byte[] codes = System.Convert.FromHexString(PdfText.EncodeHex(every));

        Assert.Multiple(() =>
        {
            Assert.That(codes, Has.None.LessThan(0x20));
            Assert.That(codes, Has.None.AnyOf(0x7F, 0x81, 0x8D, 0x8F, 0x90, 0x9D));
            Assert.That(PdfText.Measure(every, PdfFont.Regular, 10), Is.GreaterThan(0));
        });
    }
}

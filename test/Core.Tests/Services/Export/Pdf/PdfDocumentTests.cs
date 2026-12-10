using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using OSDPBench.Core.Services.Export.Pdf;
using OSDPBench.Core.Tests.Helpers;

namespace OSDPBench.Core.Tests.Services.Export.Pdf;

[TestFixture(TestOf = typeof(PdfDocument))]
public class PdfDocumentTests
{
    [Test]
    public void ToArray_WritesAFileWhoseCrossReferencesPointAtEveryObject()
    {
        var document = new PdfDocument();
        document.AddPage(PdfPageSize.Letter).DrawText(72, 72, "First", PdfFont.Regular, 12, PdfColor.Black);
        document.AddPage(PdfPageSize.A4).DrawText(72, 72, "Second", PdfFont.Bold, 12, PdfColor.Black);

        // Read throws on a header, offset, length or trailer that is out of place.
        var pdf = PdfInspector.Read(document.ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(pdf.Pages.Select(page => page.Text), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(pdf.Pages.Select(page => page.Width), Is.EqualTo(new[] { 612, 595.28 }));
            Assert.That(pdf.Pages[1].Texts.Single().Font, Is.EqualTo("F2"));
        });
    }

    [Test]
    public void DrawText_MeasuresDownFromTheTopOfThePage()
    {
        var document = new PdfDocument();
        document.AddPage(PdfPageSize.Letter).DrawText(54, 100, "Text", PdfFont.Regular, 10, PdfColor.Black);

        var text = PdfInspector.Read(document.ToArray()).Pages.Single().Texts.Single();

        Assert.Multiple(() =>
        {
            Assert.That(text.X, Is.EqualTo(54));
            Assert.That(text.Y, Is.EqualTo(792 - 100));
        });
    }

    [Test]
    public void ToArray_KeepsATitleInAnyScriptIntact()
    {
        var document = new PdfDocument { Title = "Report — 東京 Panel 3", Author = "A. Tech" };
        document.AddPage(PdfPageSize.Letter);

        var pdf = PdfInspector.Read(document.ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(pdf.InfoString("Title"), Is.EqualTo("Report — 東京 Panel 3"));
            Assert.That(pdf.InfoString("Author"), Is.EqualTo("A. Tech"));
            Assert.That(pdf.InfoString("Subject"), Is.Null, "An unset field is left out rather than written empty.");
        });
    }

    [Test]
    public void ToArray_DatesTheDocumentWithItsUtcOffset()
    {
        var document = new PdfDocument
        {
            CreationDate = new DateTimeOffset(2026, 12, 10, 9, 5, 0, TimeSpan.FromHours(-5.5))
        };
        document.AddPage(PdfPageSize.Letter);

        var pdf = PdfInspector.Read(document.ToArray());

        Assert.That(pdf.Info, Does.Contain("/CreationDate (D:20261210090500-05'30')"));
    }

    [Test]
    public void ToArray_WritesTheSameBytesWhateverTheCurrentCulture()
    {
        var created = new DateTimeOffset(2026, 12, 10, 9, 5, 0, TimeSpan.Zero);

        byte[] Write()
        {
            var document = new PdfDocument { CreationDate = created };
            document.AddPage(PdfPageSize.A4).DrawText(54.5, 100.25, "1.5", PdfFont.Regular, 9.5, PdfColor.Black);
            return document.ToArray();
        }

        byte[] invariant = Write();
        var original = CultureInfo.CurrentCulture;
        try
        {
            // German writes decimals with a comma, which PDF would read as two numbers.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.That(Write(), Is.EqualTo(invariant));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Test]
    public void ToArray_RefusesADocumentWithNoPages()
    {
        Assert.Throws<InvalidOperationException>(() => new PdfDocument().ToArray());
    }
}

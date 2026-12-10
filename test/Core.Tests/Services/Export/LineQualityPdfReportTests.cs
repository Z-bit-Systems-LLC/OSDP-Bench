using System;
using System.Linq;
using NUnit.Framework;
using OSDP.Net.LineQuality;
using OSDPBench.Core.Services.Export;
using OSDPBench.Core.Services.Export.Pdf;
using OSDPBench.Core.Tests.Helpers;

namespace OSDPBench.Core.Tests.Services.Export;

[TestFixture(TestOf = typeof(LineQualityPdfReport))]
public class LineQualityPdfReportTests
{
    private const double Margin = 54;

    private static readonly LineQualityReportMetadata Metadata = new()
    {
        TesterName = "A. Tech",
        InstallationLocation = "Building A, Level 2, Door 7",
        CableDescription = "Belden 3105A, 180 m",
        Notes = "Termination fitted at the panel.\nShield grounded at one end."
    };

    private static PdfInspector Render(LineQualityReportMetadata metadata = null, PdfPageSize? pageSize = null) =>
        PdfInspector.Read(LineQualityPdfReport.Render(LineQualityReportBuilder.CreateSampleReport(), metadata,
            pageSize ?? PdfPageSize.Letter));

    [Test]
    public void Render_CarriesEverySectionOfTheMarkdownReport()
    {
        string text = Render(Metadata).Text;

        Assert.Multiple(() =>
        {
            foreach (string expected in new[]
                     {
                         "OSDP Line Quality Test Report", "Test Information", "Summary", "Failure Breakdown",
                         "Detailed Results", "Measurement Notes", "Recommendations", "Rates Not Tested",
                         "Rate Changes That Did Not Complete", "Recommended operating baud rate: 9600",
                         "A. Tech", "Building A, Level 2, Door 7", "Belden 3105A, 180 m",
                         "The responder did not acknowledge the rate change."
                     })
            {
                Assert.That(text, Does.Contain(expected));
            }
        });
    }

    [Test]
    public void Render_KeepsTheLineBreaksInTheNotes()
    {
        string text = Render(Metadata).Text;

        Assert.That(text, Does.Contain("Termination fitted at the panel.\nShield grounded at one end."));
    }

    [Test]
    public void Render_PicksOutEveryVerdictInItsOwnColor()
    {
        var texts = Render(Metadata).Pages.SelectMany(page => page.Texts).ToArray();

        string ColorOf(string verdict) => texts.First(text => text.Text == verdict).Color;

        Assert.Multiple(() =>
        {
            string[] colors = new[] { "PASS", "MARGINAL", "FAIL", "UNTESTED" }.Select(ColorOf).ToArray();
            Assert.That(colors, Is.Unique);
            Assert.That(texts.Where(text => text.Text == "PASS").Select(text => text.Font), Has.All.EqualTo("F2"));
        });
    }

    [Test]
    public void Render_KeepsEveryLineInsideTheMargins()
    {
        var metadata = new LineQualityReportMetadata
        {
            InstallationLocation = "Building A / Level 2 / Riser 4 / Panel 3 / Door 7 " + new string('X', 120),
            Notes = string.Join(" ", Enumerable.Repeat("A long observation about the cable run.", 40))
        };

        var pdf = Render(metadata);

        Assert.Multiple(() =>
        {
            foreach (var page in pdf.Pages)
            {
                foreach (var text in page.Texts)
                {
                    var font = text.Font switch { "F2" => PdfFont.Bold, "F3" => PdfFont.Monospace, _ => PdfFont.Regular };
                    double right = text.X + PdfText.Measure(text.Text, font, text.Size);

                    Assert.That(text.X, Is.GreaterThanOrEqualTo(Margin - 0.01), text.Text);
                    Assert.That(right, Is.LessThanOrEqualTo(page.Width - Margin + 0.01), text.Text);
                }
            }
        });
    }

    [Test]
    public void Render_RunsLongNotesOntoNumberedPagesThatNameTheLine()
    {
        var metadata = new LineQualityReportMetadata
        {
            InstallationLocation = "Panel 3, Drop 2",
            Notes = string.Join("\n", Enumerable.Range(1, 150).Select(line => $"Observation {line}."))
        };

        var pdf = Render(metadata);

        Assert.Multiple(() =>
        {
            Assert.That(pdf.Pages, Has.Count.GreaterThan(2));
            Assert.That(pdf.Text, Does.Contain("Observation 150."));

            for (int index = 0; index < pdf.Pages.Count; index++)
            {
                string text = pdf.Pages[index].Text;
                Assert.That(text, Does.Contain($"Page {index + 1} of {pdf.Pages.Count}"));
                Assert.That(text, Does.Contain("OSDP Line Quality Test Report — Panel 3, Drop 2"));
            }

            // Nothing drawn below the footer rule, other than the footer itself.
            foreach (var page in pdf.Pages)
            {
                Assert.That(page.Texts.Where(text => text.Size > 7.5).Min(text => text.Y), Is.GreaterThan(46));
            }
        });
    }

    [Test]
    public void Render_PrintsTextTheFontsCannotShowAsQuestionMarksButKeepsItInTheTitle()
    {
        var pdf = Render(new LineQualityReportMetadata { InstallationLocation = "東京 Panel 3" });

        Assert.Multiple(() =>
        {
            Assert.That(pdf.Text, Does.Contain("?? Panel 3"));
            Assert.That(pdf.InfoString("Title"), Is.EqualTo("OSDP Line Quality Test Report — 東京 Panel 3"));
        });
    }

    [Test]
    public void Render_DescribesTheDocumentForTheReader()
    {
        var pdf = Render(Metadata);

        Assert.Multiple(() =>
        {
            Assert.That(pdf.InfoString("Title"), Is.EqualTo("OSDP Line Quality Test Report — Building A, Level 2, Door 7"));
            Assert.That(pdf.InfoString("Author"), Is.EqualTo("A. Tech"));
            Assert.That(pdf.InfoString("Creator"), Does.StartWith("OSDP Bench "));
        });
    }

    [Test]
    public void Render_PrintsOnThePaperAskedFor()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Render(Metadata, PdfPageSize.Letter).Pages.First().Height, Is.EqualTo(792));
            Assert.That(Render(Metadata, PdfPageSize.A4).Pages.First().Height, Is.EqualTo(841.89));
        });
    }

    [Test]
    public void Render_WorksWithoutAnyInstallationDetails()
    {
        var pdf = Render();

        Assert.Multiple(() =>
        {
            Assert.That(pdf.InfoString("Title"), Is.EqualTo("OSDP Line Quality Test Report"));
            Assert.That(pdf.InfoString("Author"), Is.Null);
            Assert.That(pdf.Text, Does.Contain("Tester Name"));
        });
    }

    [Test]
    public void Render_RefusesANullReport()
    {
        Assert.Throws<ArgumentNullException>(() => LineQualityPdfReport.Render(null!));
    }
}

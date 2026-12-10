using System.Globalization;
using NUnit.Framework;
using OSDPBench.Core.Services.Export.Pdf;

namespace OSDPBench.Core.Tests.Services.Export.Pdf;

[TestFixture(TestOf = typeof(PdfPageSize))]
public class PdfPageSizeTests
{
    [TestCase("en-US")]
    [TestCase("es-MX")]
    [TestCase("fr-CA")]
    public void ForCulture_PicksLetterWhereLetterIsTheUsualPaper(string culture)
    {
        Assert.That(PdfPageSize.ForCulture(new CultureInfo(culture)), Is.EqualTo(PdfPageSize.Letter));
    }

    [TestCase("en-GB")]
    [TestCase("de-DE")]
    [TestCase("ja-JP")]
    [TestCase("zh-Hans-CN")]
    [TestCase("de")]
    public void ForCulture_PicksA4Elsewhere(string culture)
    {
        Assert.That(PdfPageSize.ForCulture(new CultureInfo(culture)), Is.EqualTo(PdfPageSize.A4));
    }

    [Test]
    public void ForCulture_DoesNotMistakeALanguageForACountry()
    {
        Assert.Multiple(() =>
        {
            // Catalan, whose language code is Canada's country code.
            Assert.That(PdfPageSize.ForCulture(new CultureInfo("ca-ES")), Is.EqualTo(PdfPageSize.A4));
            Assert.That(PdfPageSize.ForCulture(CultureInfo.InvariantCulture), Is.EqualTo(PdfPageSize.A4));
        });
    }
}

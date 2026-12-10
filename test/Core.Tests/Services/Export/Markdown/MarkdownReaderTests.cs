using System.Linq;
using NUnit.Framework;
using OSDPBench.Core.Services.Export.Markdown;

namespace OSDPBench.Core.Tests.Services.Export.Markdown;

[TestFixture(TestOf = typeof(MarkdownReader))]
public class MarkdownReaderTests
{
    [Test]
    public void Read_RecognisesEveryKindOfBlockTheReportUses()
    {
        const string markdown = """
                                # Title

                                ## Section

                                **Overall result: PASS**

                                | Field | Value |
                                |---|---|
                                | Tester Name | A. Tech |

                                > A **PASS** bounds the loss rate.

                                - first
                                - second
                                """;

        var blocks = MarkdownReader.Read(markdown);

        Assert.Multiple(() =>
        {
            Assert.That(blocks.Select(block => block.Kind), Is.EqualTo(new[]
            {
                MarkdownBlockKind.Heading, MarkdownBlockKind.Heading, MarkdownBlockKind.Paragraph,
                MarkdownBlockKind.Table, MarkdownBlockKind.Quote, MarkdownBlockKind.ListItem,
                MarkdownBlockKind.ListItem
            }));
            Assert.That(blocks.Take(2).Select(block => block.Level), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(blocks[2].Inlines.Single(), Is.EqualTo(new MarkdownInline("Overall result: PASS", MarkdownInlineKind.Strong)));
            Assert.That(blocks[4].Inlines.Select(inline => inline.Kind), Is.EqualTo(new[]
            {
                MarkdownInlineKind.Text, MarkdownInlineKind.Strong, MarkdownInlineKind.Text
            }));
            Assert.That(Text(blocks[6]), Is.EqualTo("second"));
        });
    }

    [Test]
    public void Read_TakesEachColumnsAlignmentFromTheDelimiterRow()
    {
        var table = MarkdownReader.Read("| A | B | C | D |\n|:---|---:|:---:|---|\n| 1 | 2 | 3 | 4 |")
            .Single().Table;

        Assert.That(table!.Alignments, Is.EqualTo(new[]
        {
            MarkdownAlignment.Left, MarkdownAlignment.Right, MarkdownAlignment.Center, MarkdownAlignment.Left
        }));
    }

    [Test]
    public void Read_FitsEveryRowToTheHeaderWhateverItsCellCount()
    {
        // A value with a pipe in it, which OSDP.Net writes as it was typed.
        var table = MarkdownReader.Read("| Field | Value |\n|---|---|\n| Location | Panel | 3 |\n| Cable |")
            .Single().Table;

        Assert.Multiple(() =>
        {
            Assert.That(table!.Rows.Select(row => row.Count), Is.EqualTo(new[] { 2, 2 }));
            Assert.That(table.Rows[1][1], Is.Empty);
        });
    }

    [Test]
    public void Read_KeepsAnEscapedPipeInsideItsCell()
    {
        var table = MarkdownReader.Read(@"| Field | Value |" + "\n|---|---|\n" + @"| Location | A \| B |")
            .Single().Table;

        Assert.That(table!.Rows[0][1].Single().Text, Is.EqualTo("A | B"));
    }

    [Test]
    public void Read_KeepsTheLineBreaksTypedInsideAParagraph()
    {
        var paragraph = MarkdownReader.Read("Termination fitted at the panel.\nShield grounded at one end.").Single();

        Assert.That(paragraph.Inlines.Select(inline => inline.Kind), Is.EqualTo(new[]
        {
            MarkdownInlineKind.Text, MarkdownInlineKind.LineBreak, MarkdownInlineKind.Text
        }));
    }

    [Test]
    public void Read_EndsAParagraphWhereAnotherBlockBegins()
    {
        var blocks = MarkdownReader.Read("Notes follow\n# Heading\n- item\n> quote");

        Assert.That(blocks.Select(block => block.Kind), Is.EqualTo(new[]
        {
            MarkdownBlockKind.Paragraph, MarkdownBlockKind.Heading, MarkdownBlockKind.ListItem, MarkdownBlockKind.Quote
        }));
    }

    [Test]
    public void ReadInlines_SeparatesStrongAndCodeFromPlainText()
    {
        var inlines = MarkdownReader.ReadInlines("Re-run with `--profile extended` for **commissioning**.");

        Assert.That(inlines, Is.EqualTo(new[]
        {
            new MarkdownInline("Re-run with ", MarkdownInlineKind.Text),
            new MarkdownInline("--profile extended", MarkdownInlineKind.Code),
            new MarkdownInline(" for ", MarkdownInlineKind.Text),
            new MarkdownInline("commissioning", MarkdownInlineKind.Strong),
            new MarkdownInline(".", MarkdownInlineKind.Text)
        }));
    }

    [Test]
    public void ReadInlines_LeavesAMarkerWithoutAPartnerAsText()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Text(MarkdownReader.ReadInlines("5 ** 2 and a ` tick")), Is.EqualTo("5 ** 2 and a ` tick"));
            Assert.That(MarkdownReader.ReadInlines("5 ** 2").Single().Kind, Is.EqualTo(MarkdownInlineKind.Text));
        });
    }

    [Test]
    public void ReadInlines_HonoursEscapesButKeepsTheBackslashesOfAPath()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Text(MarkdownReader.ReadInlines(@"\*not bold\*")), Is.EqualTo("*not bold*"));
            Assert.That(Text(MarkdownReader.ReadInlines(@"C:\jobs\site-a")), Is.EqualTo(@"C:\jobs\site-a"));
        });
    }

    private static string Text(MarkdownBlock block) => Text(block.Inlines);

    private static string Text(System.Collections.Generic.IEnumerable<MarkdownInline> inlines) =>
        string.Concat(inlines.Select(inline => inline.Text));
}

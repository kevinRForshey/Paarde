using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Tests.SpecTodo;

// The Spec ToDo page's document pane.
public class MarkdownBlockParserTests
{
    private static string TextOf(MarkdownBlock block) => string.Concat(block.Spans.Select(s => s.Text));

    [Fact]
    public void ParsesHeadingsParagraphsAndRules()
    {
        var blocks = MarkdownBlockParser.Parse("# Title #\n\nSome text\nwrapped [here](x.md).\n\n---\n### Sub");

        Assert.Collection(
            blocks,
            b => { Assert.Equal(MarkdownBlockKind.Heading, b.Kind); Assert.Equal(1, b.Level); Assert.Equal("Title", TextOf(b)); },
            b => { Assert.Equal(MarkdownBlockKind.Paragraph, b.Kind); Assert.Equal("Some text wrapped here.", TextOf(b)); Assert.Equal((2, 3), (b.Line, b.EndLine)); },
            b => Assert.Equal(MarkdownBlockKind.Rule, b.Kind),
            b => { Assert.Equal(MarkdownBlockKind.Heading, b.Kind); Assert.Equal(3, b.Level); });
    }

    [Fact]
    public void ParsesNestedTaskAndNumberedLists()
    {
        var blocks = MarkdownBlockParser.Parse("- [ ] T1 first\n  more detail\n  - [x] child\n1. step");

        Assert.Equal(3, blocks.Count);
        Assert.Equal((0, 1, false, "T1 first more detail"), (blocks[0].Level, blocks[0].EndLine, blocks[0].Checked, TextOf(blocks[0])));
        Assert.Equal((1, true), (blocks[1].Level, blocks[1].Checked));
        Assert.Equal((0, "1.", (bool?)null), (blocks[2].Level, blocks[2].Marker, blocks[2].Checked));
    }

    [Fact]
    public void ParsesCodeFrontMatterQuotesAndTables()
    {
        var blocks = MarkdownBlockParser.Parse("---\ntitle: x\n---\n```cs\nvar a = 1;\n- not a list\n```\n> quoted\n> more\n\n| A | B |\n|---|:-:|\n| 1 | 2 |");

        Assert.Equal(MarkdownBlockKind.Code, blocks[0].Kind);
        Assert.Equal("title: x", blocks[0].Text);
        Assert.Equal(MarkdownBlockKind.Code, blocks[1].Kind);
        Assert.Equal("var a = 1;\n- not a list", blocks[1].Text);
        Assert.Equal((MarkdownBlockKind.Quote, "quoted more"), (blocks[2].Kind, TextOf(blocks[2])));
        Assert.Equal(MarkdownBlockKind.TableRow, blocks[3].Kind);
        Assert.True(blocks[3].IsHeader);
        Assert.Equal("A" + MarkdownBlock.CellSeparator + "B", TextOf(blocks[3]));
        Assert.False(blocks[4].IsHeader);
        Assert.Equal(12, blocks[4].Line);
        Assert.Equal(5, blocks.Count);
    }

    [Fact]
    public void IndexOfLineFindsTheBlockHoldingALine()
    {
        var blocks = MarkdownBlockParser.Parse("# A\n\npara\nwrap\n\n- item");

        Assert.Equal(0, MarkdownBlockParser.IndexOfLine(blocks, 0));
        Assert.Equal(-1, MarkdownBlockParser.IndexOfLine(blocks, 1));
        Assert.Equal(1, MarkdownBlockParser.IndexOfLine(blocks, 3));
        Assert.Equal(2, MarkdownBlockParser.IndexOfLine(blocks, 5));
        Assert.Equal(-1, MarkdownBlockParser.IndexOfLine(blocks, -1));
        Assert.Equal(-1, MarkdownBlockParser.IndexOfLine(blocks, 99));
        Assert.Empty(MarkdownBlockParser.Parse(null));
    }
}

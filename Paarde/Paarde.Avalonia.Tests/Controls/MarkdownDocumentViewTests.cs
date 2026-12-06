using Avalonia.Controls;
using Avalonia.Media;

using Paarde.Avalonia.Controls;
using Paarde.Core.Helpers;

namespace Paarde.Avalonia.Tests.Controls;

// specs/spec-todo R9: the Spec ToDo page's document pane.
public class MarkdownDocumentViewTests
{
    private const string Doc = "# Title\n\n- [ ] One\n- [x] Two\n\n```\ncode\n```\n";

    private static Border Block(MarkdownDocumentView view, int index) => (Border)view.Children[index];

    private static bool IsHighlighted(Border border) => border.Background is ISolidColorBrush { Color.A: > 0 };

    [Fact]
    public void Blocks_RenderOneBorderPerBlock()
    {
        var view = new MarkdownDocumentView { Blocks = MarkdownBlockParser.Parse(Doc) };

        Assert.Equal(4, view.Children.Count);
        var heading = Assert.IsType<SelectableTextBlock>(Block(view, 0).Child);
        Assert.Equal(FontWeight.SemiBold, heading.FontWeight);
        Assert.Equal("☑  Two", Assert.IsType<SelectableTextBlock>(Block(view, 2).Child).Inlines!.Text);

        view.Blocks = null;
        Assert.Empty(view.Children);
    }

    [Fact]
    public void HighlightLine_MarksOnlyTheBlockHoldingThatLine()
    {
        var view = new MarkdownDocumentView { Blocks = MarkdownBlockParser.Parse(Doc) };
        Assert.DoesNotContain(view.Children.Cast<Border>(), IsHighlighted);

        view.HighlightLine = 3;
        Assert.Equal([false, false, true, false], view.Children.Cast<Border>().Select(IsHighlighted));

        view.HighlightLine = 1; // a blank line: nothing
        Assert.DoesNotContain(view.Children.Cast<Border>(), IsHighlighted);

        view.HighlightLine = 6;
        view.Blocks = MarkdownBlockParser.Parse(Doc); // survives a rebuild
        Assert.True(IsHighlighted(Block(view, 3)));
    }
}

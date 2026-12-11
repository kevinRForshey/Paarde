using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Avalonia.Controls;

// Read-only rendering of a whole Markdown document (MarkdownBlockParser's blocks) for the Spec
// ToDo page's document pane. HighlightLine marks the block holding that 0-based source line - the
// checklist's selected item - and scrolls it into view.
public class MarkdownDocumentView : StackPanel
{
    public static readonly StyledProperty<IReadOnlyList<MarkdownBlock>?> BlocksProperty =
        AvaloniaProperty.Register<MarkdownDocumentView, IReadOnlyList<MarkdownBlock>?>(nameof(Blocks));

    public static readonly StyledProperty<int> HighlightLineProperty =
        AvaloniaProperty.Register<MarkdownDocumentView, int>(nameof(HighlightLine), -1);

    private static readonly FontFamily CodeFontFamily = new("Cascadia Mono,Consolas,monospace");

    private readonly List<Border> _blockBorders = new();
    private Border? _highlighted;

    static MarkdownDocumentView()
    {
        BlocksProperty.Changed.AddClassHandler<MarkdownDocumentView>((view, _) => view.Rebuild());
        HighlightLineProperty.Changed.AddClassHandler<MarkdownDocumentView>((view, _) => view.UpdateHighlight());
    }

    public MarkdownDocumentView()
    {
        Spacing = 2;
    }

    public IReadOnlyList<MarkdownBlock>? Blocks
    {
        get => GetValue(BlocksProperty);
        set => SetValue(BlocksProperty, value);
    }

    public int HighlightLine
    {
        get => GetValue(HighlightLineProperty);
        set => SetValue(HighlightLineProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();
        _blockBorders.Clear();
        _highlighted = null;

        foreach (var block in Blocks ?? [])
        {
            var border = new Border
            {
                Child = BuildBlock(block),
                Padding = new Thickness(6, 2),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(3, 0, 0, 0),
                BorderBrush = Brushes.Transparent,
                Background = Brushes.Transparent,
                Margin = MarginFor(block),
            };
            if (Children.Count == 0)
            {
                // The first block sits at the top of its container; its heading gap would only push it down.
                border.Margin = new Thickness(border.Margin.Left, 0, border.Margin.Right, border.Margin.Bottom);
            }

            _blockBorders.Add(border);
            Children.Add(border);
        }

        UpdateHighlight();
    }

    private void UpdateHighlight()
    {
        if (_highlighted is not null)
        {
            _highlighted.Background = Brushes.Transparent;
            _highlighted.BorderBrush = Brushes.Transparent;
            _highlighted = null;
        }

        var index = Blocks is { } blocks ? MarkdownBlockParser.IndexOfLine(blocks, HighlightLine) : -1;
        if (index < 0 || index >= _blockBorders.Count)
        {
            return;
        }

        var accent = this.TryFindResource("SystemAccentColor", ActualThemeVariant, out var value) && value is Color color
            ? color
            : Colors.DodgerBlue;
        _highlighted = _blockBorders[index];
        _highlighted.Background = new SolidColorBrush(accent, 0.18);
        _highlighted.BorderBrush = new SolidColorBrush(accent);

        // After layout, so a freshly rebuilt document has positions to scroll to.
        var target = _highlighted;
        Dispatcher.UIThread.Post(() => target.BringIntoView(), DispatcherPriority.Background);
    }

    private static Thickness MarginFor(MarkdownBlock block) => block.Kind switch
    {
        MarkdownBlockKind.Heading => new Thickness(0, block.Level <= 2 ? 14 : 8, 0, 2),
        MarkdownBlockKind.Paragraph or MarkdownBlockKind.Code or MarkdownBlockKind.Quote => new Thickness(0, 4),
        MarkdownBlockKind.ListItem => new Thickness(20 * block.Level, 0, 0, 0),
        MarkdownBlockKind.Rule => new Thickness(0, 8),
        _ => default,
    };

    private static Control BuildBlock(MarkdownBlock block)
    {
        switch (block.Kind)
        {
            case MarkdownBlockKind.Rule:
                return new Border { Height = 1, Background = new SolidColorBrush(Colors.Gray, 0.5) };

            case MarkdownBlockKind.Code:
                return new Border
                {
                    Background = new SolidColorBrush(Colors.Gray, 0.15),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 6),
                    Child = new SelectableTextBlock
                    {
                        Text = block.Text,
                        FontFamily = CodeFontFamily,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                    },
                };

            case MarkdownBlockKind.Quote:
                return new Border
                {
                    BorderBrush = new SolidColorBrush(Colors.Gray, 0.6),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 2, 0, 2),
                    Child = Text(block, prefix: null, fontStyle: FontStyle.Italic, opacity: 0.85),
                };

            case MarkdownBlockKind.Heading:
                var heading = Text(block, prefix: null);
                heading.FontSize = block.Level switch { 1 => 24, 2 => 20, 3 => 17, 4 => 15, _ => 14 };
                heading.FontWeight = FontWeight.SemiBold;
                return heading;

            case MarkdownBlockKind.ListItem:
                var prefix = block.Checked switch
                {
                    true => "☑  ",
                    false => "☐  ",
                    null => block.Marker + "  ",
                };
                return Text(block, prefix, opacity: block.Checked == true ? 0.7 : 1);

            case MarkdownBlockKind.TableRow:
                var row = Text(block, prefix: null);
                if (block.IsHeader)
                {
                    row.FontWeight = FontWeight.SemiBold;
                }

                return row;

            default:
                return Text(block, prefix: null);
        }
    }

    private static SelectableTextBlock Text(MarkdownBlock block, string? prefix, FontStyle fontStyle = FontStyle.Normal, double opacity = 1)
    {
        var textBlock = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontStyle = fontStyle,
            Opacity = opacity,
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (prefix is not null)
        {
            textBlock.Inlines!.Add(new Run(prefix) { FontStyle = fontStyle });
        }

        foreach (var span in block.Spans)
        {
            textBlock.Inlines!.Add(MarkdownTextBlock.BuildRun(span, fontStyle));
        }

        return textBlock;
    }
}

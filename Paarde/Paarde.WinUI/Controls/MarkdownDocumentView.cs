using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Paarde.Core.Helpers;
using Paarde.Core.Models;

using Windows.UI;
using Windows.UI.ViewManagement;

using FontStyle = Windows.UI.Text.FontStyle;

namespace Paarde.WinUI.Controls;

// Port of Paarde.Avalonia's MarkdownDocumentView: read-only rendering of a whole Markdown document
// (MarkdownBlockParser's blocks) for the Spec ToDo page's document pane. HighlightLine marks the
// block holding that 0-based source line - the checklist's selected item - and scrolls it into view.
public sealed partial class MarkdownDocumentView : StackPanel
{
    public static readonly DependencyProperty BlocksProperty =
        DependencyProperty.Register(nameof(Blocks), typeof(IReadOnlyList<MarkdownBlock>), typeof(MarkdownDocumentView),
            new PropertyMetadata(null, (d, _) => ((MarkdownDocumentView)d).Rebuild()));

    public static readonly DependencyProperty HighlightLineProperty =
        DependencyProperty.Register(nameof(HighlightLine), typeof(int), typeof(MarkdownDocumentView),
            new PropertyMetadata(-1, (d, _) => ((MarkdownDocumentView)d).UpdateHighlight()));

    private static readonly FontFamily CodeFontFamily = new("Cascadia Mono, Consolas");
    private static readonly SolidColorBrush TransparentBrush = new(Colors.Transparent);
    private static readonly Lazy<Color> AccentColor = new(() => new UISettings().GetColorValue(UIColorType.Accent));

    private readonly List<Border> _blockBorders = new();
    private Border? _highlighted;

    public MarkdownDocumentView()
    {
        Spacing = 2;
    }

    public IReadOnlyList<MarkdownBlock>? Blocks
    {
        get => (IReadOnlyList<MarkdownBlock>?)GetValue(BlocksProperty);
        set => SetValue(BlocksProperty, value);
    }

    public int HighlightLine
    {
        get => (int)GetValue(HighlightLineProperty);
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
                Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(3, 0, 0, 0),
                BorderBrush = TransparentBrush,
                Background = TransparentBrush,
                Margin = MarginFor(block),
            };
            _blockBorders.Add(border);
            Children.Add(border);
        }

        UpdateHighlight();
    }

    private void UpdateHighlight()
    {
        if (_highlighted is not null)
        {
            _highlighted.Background = TransparentBrush;
            _highlighted.BorderBrush = TransparentBrush;
            _highlighted = null;
        }

        var index = Blocks is { } blocks ? MarkdownBlockParser.IndexOfLine(blocks, HighlightLine) : -1;
        if (index < 0 || index >= _blockBorders.Count)
        {
            return;
        }

        var accent = AccentColor.Value;
        _highlighted = _blockBorders[index];
        _highlighted.Background = new SolidColorBrush(accent) { Opacity = 0.18 };
        _highlighted.BorderBrush = new SolidColorBrush(accent);

        // After layout, so a freshly rebuilt document has positions to scroll to.
        var target = _highlighted;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = true }));
    }

    private static Thickness MarginFor(MarkdownBlock block) => block.Kind switch
    {
        MarkdownBlockKind.Heading => new Thickness(0, block.Level <= 2 ? 14 : 8, 0, 2),
        MarkdownBlockKind.Paragraph or MarkdownBlockKind.Code or MarkdownBlockKind.Quote => new Thickness(0, 4, 0, 4),
        MarkdownBlockKind.ListItem => new Thickness(20 * block.Level, 0, 0, 0),
        MarkdownBlockKind.Rule => new Thickness(0, 8, 0, 8),
        _ => default,
    };

    private static FrameworkElement BuildBlock(MarkdownBlock block)
    {
        switch (block.Kind)
        {
            case MarkdownBlockKind.Rule:
                return new Border { Height = 1, Background = new SolidColorBrush(Colors.Gray) { Opacity = 0.5 } };

            case MarkdownBlockKind.Code:
                return new Border
                {
                    Background = new SolidColorBrush(Colors.Gray) { Opacity = 0.15 },
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 6, 8, 6),
                    Child = new TextBlock
                    {
                        Text = block.Text,
                        FontFamily = CodeFontFamily,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        IsTextSelectionEnabled = true,
                    },
                };

            case MarkdownBlockKind.Quote:
                return new Border
                {
                    BorderBrush = new SolidColorBrush(Colors.Gray) { Opacity = 0.6 },
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 2, 0, 2),
                    Child = Text(block, prefix: null, fontStyle: FontStyle.Italic, opacity: 0.85),
                };

            case MarkdownBlockKind.Heading:
                var heading = Text(block, prefix: null);
                heading.FontSize = block.Level switch { 1 => 24, 2 => 20, 3 => 17, 4 => 15, _ => 14 };
                heading.FontWeight = FontWeights.SemiBold;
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
                    row.FontWeight = FontWeights.SemiBold;
                }

                return row;

            default:
                return Text(block, prefix: null);
        }
    }

    private static TextBlock Text(MarkdownBlock block, string? prefix, FontStyle fontStyle = FontStyle.Normal, double opacity = 1)
    {
        var textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontStyle = fontStyle,
            Opacity = opacity,
            IsTextSelectionEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };

        MarkdownTextBlock.AppendSpans(textBlock, prefix, block.Spans, fontStyle);
        return textBlock;
    }
}

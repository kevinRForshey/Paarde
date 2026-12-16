using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace Paarde.Avalonia.Views.Workbench;

public partial class ToolStrip : UserControl
{
    public static readonly StyledProperty<IEnumerable?> TopItemsProperty =
        AvaloniaProperty.Register<ToolStrip, IEnumerable?>(nameof(TopItems));

    public static readonly StyledProperty<IEnumerable?> BottomItemsProperty =
        AvaloniaProperty.Register<ToolStrip, IEnumerable?>(nameof(BottomItems));

    public ToolStrip() => InitializeComponent();

    // Windows of the side next to this strip, top-aligned.
    public IEnumerable? TopItems
    {
        get => GetValue(TopItemsProperty);
        set => SetValue(TopItemsProperty, value);
    }

    // The left strip's bottom-panel windows, bottom-aligned (R2.1).
    public IEnumerable? BottomItems
    {
        get => GetValue(BottomItemsProperty);
        set => SetValue(BottomItemsProperty, value);
    }
}

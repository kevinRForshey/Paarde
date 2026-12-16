using System.Collections;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class ToolStrip : UserControl
{
    public ToolStrip()
    {
        InitializeComponent();
    }

    // Windows of the side next to this strip, top-aligned.
    public IEnumerable? TopItems
    {
        get => TopGroup.ItemsSource as IEnumerable;
        set => TopGroup.ItemsSource = value;
    }

    // The left strip's bottom-panel windows, bottom-aligned (R2.1).
    public IEnumerable? BottomItems
    {
        get => BottomGroup.ItemsSource as IEnumerable;
        set => BottomGroup.ItemsSource = value;
    }
}

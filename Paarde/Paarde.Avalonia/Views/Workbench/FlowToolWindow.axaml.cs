using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class FlowToolWindow : UserControl
{
    public FlowToolWindow() => InitializeComponent();

    // R5.2.2: a click on a row's content goes there. Clicks on the expander chevron toggle only.
    private void OnTreeTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Control source || source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null)
        {
            return;
        }

        if (source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is FlowTreeNode node)
        {
            Activate(node);
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && FlowTree.SelectedItem is FlowTreeNode node)
        {
            Activate(node);
            e.Handled = true;
        }
    }

    // A blocked step's command refuses by itself (CanExecute), so a dimmed row does nothing.
    private static void Activate(FlowTreeNode node)
    {
        if (node.IsEnabled && node.ActivateCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}

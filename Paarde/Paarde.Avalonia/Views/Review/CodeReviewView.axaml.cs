using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.Views.Review;

public partial class CodeReviewView : UserControl
{
    public CodeReviewView()
    {
        InitializeComponent();
        this.FindControl<ListBox>("ItemList")!.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
    }

    // R2.8: Space ticks or unticks the selected row (when it may be ticked).
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && DataContext is CodeReviewViewModel { SelectedItem: { NeedsCheckbox: true } item }
            && (item.CanTick || item.IsReviewed))
        {
            item.IsReviewed = !item.IsReviewed;
            e.Handled = true;
        }
    }
}

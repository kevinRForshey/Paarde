using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Paarde.Presentation.ViewModels.Review;

using Windows.System;

namespace Paarde.WinUI.Views.Review;

public sealed partial class CodeReviewView : UserControl
{
    public CodeReviewView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(ViewModel, DataContext))
            {
                ViewModel = DataContext as CodeReviewViewModel;
                Bindings.Update();
            }
        };

        ItemList.PreviewKeyDown += OnListPreviewKeyDown;
    }

    // Mirrors DataContext for x:Bind (see ReviewPanelControl).
    public CodeReviewViewModel? ViewModel { get; private set; }

    // R2.8: Space ticks or unticks the selected row (when it may be ticked).
    private void OnListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Space && ViewModel is { SelectedItem: { NeedsCheckbox: true } item }
            && (item.CanTick || item.IsReviewed))
        {
            item.IsReviewed = !item.IsReviewed;
            e.Handled = true;
        }
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;
using Paarde.WinUI.Helpers;

namespace Paarde.WinUI.Views;

public sealed partial class ComposePanelControl : UserControl
{
    // DataContext is supplied externally (PromptView, later the Assistant panel), so
    // ViewModel just mirrors it for x:Bind rather than resolving from DI.
    public PromptViewModel? ViewModel { get; private set; }

    public ComposePanelControl()
    {
        InitializeComponent();
        _ = new PromptMentionInput(PromptTextBox, MentionList, SuggestedRelevantFilesList, () => ViewModel);

        DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(ViewModel, DataContext))
            {
                ViewModel = DataContext as PromptViewModel;
                Bindings.Update();
            }
        };
    }

    // Inside the ScrollViewer the grid is measured with unlimited height, so its * row would only
    // ever get the prompt box's MinHeight; a minimum of the viewport's height (less RootGrid's
    // margin) gives that row the spare space back whenever everything fits.
    private void OnRootScrollViewerSizeChanged(object sender, SizeChangedEventArgs e) =>
        RootGrid.MinHeight = Math.Max(0, e.NewSize.Height - RootGrid.Margin.Top - RootGrid.Margin.Bottom);

    private void OnAgentOutputTextChanged(object sender, TextChangedEventArgs e) => PromptMentionInput.PinToEnd(sender);

    // The view model switches to the picked directory; clearing the selection is deferred until
    // after this SelectionChanged so the ComboBox actually returns to its placeholder.
    private void OnRecentWorkingDirectorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is { } viewModel && RecentWorkingDirectoryComboBox.SelectedItem is string selected)
        {
            viewModel.SelectedRecentWorkingDirectory = selected;
            DispatcherQueue.TryEnqueue(() => RecentWorkingDirectoryComboBox.SelectedIndex = -1);
        }
    }

    // NumberBox reports NaN when the box is cleared; keep the last valid value instead.
    private void OnTimeoutValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (ViewModel is { } viewModel && !double.IsNaN(args.NewValue))
        {
            viewModel.TimeoutSeconds = (int)args.NewValue;
        }
    }
}

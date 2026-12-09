using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;
using Paarde.WinUI.Helpers;

namespace Paarde.WinUI.Views;

// The guided flow's Compose page - port of Paarde.Avalonia's PromptView. Its own layout (not
// ComposePanelControl, which the Assistant panel keeps with its Send button); the @mention and
// suggestion handling is the shared PromptMentionInput, and the recent-folder and timeout
// handlers match ComposePanelControl's.
public sealed partial class PromptView : Page
{
    public PromptViewModel ViewModel
    {
        get;
    }

    public PromptView()
    {
        ViewModel = App.GetService<PromptViewModel>();
        InitializeComponent();
        _ = new PromptMentionInput(PromptTextBox, MentionList, SuggestedRelevantFilesList, () => ViewModel);
    }

    private void OnAgentOutputTextChanged(object sender, TextChangedEventArgs e) => PromptMentionInput.PinToEnd(sender);

    // The view model switches to the picked directory; clearing the selection is deferred until
    // after this SelectionChanged so the ComboBox actually returns to its placeholder.
    private void OnRecentWorkingDirectorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RecentWorkingDirectoryComboBox.SelectedItem is string selected)
        {
            ViewModel.SelectedRecentWorkingDirectory = selected;
            DispatcherQueue.TryEnqueue(() => RecentWorkingDirectoryComboBox.SelectedIndex = -1);
        }
    }

    // NumberBox reports NaN when the box is cleared; keep the last valid value instead.
    private void OnTimeoutValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!double.IsNaN(args.NewValue))
        {
            ViewModel.TimeoutSeconds = (int)args.NewValue;
        }
    }
}

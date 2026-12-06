using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Paarde.Core.Helpers;
using Paarde.Presentation.ViewModels;

using Windows.System;

namespace Paarde.WinUI.Views;

// The guided flow's Compose page - port of Paarde.Avalonia's PromptView. Its own layout (not
// ComposePanelControl, which the Assistant panel keeps with its Send button), so the @mention,
// suggestion, recent-folder and timeout handlers are the same as ComposePanelControl's.
public sealed partial class PromptView : Page
{
    public PromptViewModel ViewModel
    {
        get;
    }

    // Which `@mention` (if any) the caret is currently inside, as of the last TextChanged.
    private MentionTrigger? _activeMentionTrigger;

    public PromptView()
    {
        ViewModel = App.GetService<PromptViewModel>();
        InitializeComponent();
    }

    // Keeps the live agent output pinned to its newest text as it streams in.
    private void OnAgentOutputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectionStart = box.Text.Length;
        }
    }

    private void OnPromptTextBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        _activeMentionTrigger = MentionTriggerDetector.FindActiveTrigger(PromptTextBox.Text, PromptTextBox.SelectionStart);

        if (_activeMentionTrigger is { } trigger)
        {
            ViewModel.UpdateMentionSuggestions(trigger.Query);
        }
        else
        {
            ViewModel.CloseMentionPopup();
        }
    }

    // Up/Down move the highlighted suggestion, Enter/Tab accept it (without inserting their usual
    // newline/tab), Escape just closes the popup.
    private void OnPromptTextBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!ViewModel.HasMentionSuggestions)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape:
                ViewModel.CloseMentionPopup();
                e.Handled = true;
                break;

            case VirtualKey.Enter:
            case VirtualKey.Tab:
                var toInsert = MentionList.SelectedItem as string ?? ViewModel.MentionSuggestions.FirstOrDefault();
                if (toInsert is not null)
                {
                    InsertMention(toInsert);
                }

                e.Handled = true;
                break;

            case VirtualKey.Down:
                MoveMentionSelection(1);
                e.Handled = true;
                break;

            case VirtualKey.Up:
                MoveMentionSelection(-1);
                e.Handled = true;
                break;
        }
    }

    private void OnMentionSuggestionDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (MentionList.SelectedItem is string selected)
        {
            InsertMention(selected);
        }
    }

    private void OnSuggestedRelevantFileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (SuggestedRelevantFilesList.SelectedItem is string selected)
        {
            ViewModel.AttachSuggestedFile(selected);
        }
    }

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

    private void MoveMentionSelection(int delta)
    {
        var count = ViewModel.MentionSuggestions.Count;
        if (count == 0)
        {
            return;
        }

        var currentIndex = MentionList.SelectedIndex < 0 ? -1 : MentionList.SelectedIndex;
        MentionList.SelectedIndex = ((currentIndex + delta) % count + count) % count;
        MentionList.ScrollIntoView(MentionList.SelectedItem);
    }

    // Replaces the typed "@query" with the full "@relative/path " token and attaches the file.
    private void InsertMention(string relativePath)
    {
        if (_activeMentionTrigger is not { } trigger)
        {
            return;
        }

        var text = PromptTextBox.Text;
        var caretIndex = Math.Clamp(PromptTextBox.SelectionStart, 0, text.Length);
        var insertion = $"@{relativePath} ";

        PromptTextBox.Text = text[..trigger.TriggerStart] + insertion + text[caretIndex..];
        PromptTextBox.SelectionStart = trigger.TriggerStart + insertion.Length;

        _activeMentionTrigger = null;
        ViewModel.AttachMentionedFile(relativePath);
    }
}

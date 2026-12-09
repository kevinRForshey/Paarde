using Avalonia.Controls;
using Avalonia.Input;

using Paarde.Core.Helpers;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Helpers;

// The prompt box's `@mention` popup and suggested-files list, shared by PromptView and
// ComposePanelControl so the two can't drift: typing "@query" fills the popup, Up/Down move its
// highlight, Enter/Tab accept, Escape closes, and a double-click on either list attaches the file.
// viewModel returns null while the host is being torn down (ComposePanelControl's DataContext is
// cleared before the TextBox's last TextChanged), and then nothing happens.
public sealed class PromptMentionInput
{
    private readonly TextBox _prompt;
    private readonly ListBox _mentions;
    private readonly ListBox _suggestedFiles;
    private readonly Func<PromptViewModel?> _viewModel;

    // Which `@mention` the caret is inside, as of the last TextChanged; null means the popup is
    // closed. It's about this TextBox's own Text/CaretIndex, not application state.
    private MentionTrigger? _activeTrigger;

    public PromptMentionInput(TextBox prompt, ListBox mentions, ListBox suggestedFiles, Func<PromptViewModel?> viewModel)
    {
        _prompt = prompt;
        _mentions = mentions;
        _suggestedFiles = suggestedFiles;
        _viewModel = viewModel;

        _prompt.TextChanged += OnPromptTextChanged;
        _prompt.KeyDown += OnPromptKeyDown;
        _mentions.DoubleTapped += OnMentionDoubleTapped;
        _suggestedFiles.DoubleTapped += OnSuggestedFileDoubleTapped;
    }

    // Keeps a streaming output box pinned to its newest text.
    public static void PinToEnd(object? sender)
    {
        if (sender is TextBox box && box.Text is { } text)
        {
            box.CaretIndex = text.Length;
        }
    }

    private void OnPromptTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_viewModel() is not { } viewModel)
        {
            return;
        }

        _activeTrigger = MentionTriggerDetector.FindActiveTrigger(_prompt.Text ?? string.Empty, _prompt.CaretIndex);
        if (_activeTrigger is { } trigger)
        {
            viewModel.UpdateMentionSuggestions(trigger.Query);
        }
        else
        {
            viewModel.CloseMentionPopup();
        }
    }

    // Enter/Tab must not also insert their newline/tab into the AcceptsReturn TextBox, hence
    // e.Handled; Escape closes the popup without touching the typed text.
    private void OnPromptKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel() is not { HasMentionSuggestions: true } viewModel)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                viewModel.CloseMentionPopup();
                break;

            case Key.Enter:
            case Key.Tab:
                if ((_mentions.SelectedItem as string ?? viewModel.MentionSuggestions.FirstOrDefault()) is { } toInsert)
                {
                    InsertMention(viewModel, toInsert);
                }

                break;

            case Key.Down:
                MoveSelection(viewModel, 1);
                break;

            case Key.Up:
                MoveSelection(viewModel, -1);
                break;

            default:
                return;
        }

        e.Handled = true;
    }

    private void OnMentionDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_viewModel() is { } viewModel && _mentions.SelectedItem is string selected)
        {
            InsertMention(viewModel, selected);
        }
    }

    // Unlike a mention pick this leaves the prompt text alone: it only attaches the file, so the
    // list loses just this one entry.
    private void OnSuggestedFileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_viewModel() is { } viewModel && _suggestedFiles.SelectedItem is string selected)
        {
            viewModel.AttachSuggestedFile(selected);
        }
    }

    private void MoveSelection(PromptViewModel viewModel, int delta)
    {
        if (viewModel.MentionSuggestions.Count > 0)
        {
            _mentions.SelectedIndex = MentionTriggerDetector.MoveSelection(_mentions.SelectedIndex, delta, viewModel.MentionSuggestions.Count);
        }
    }

    // Replaces the typed "@query" with "@relative/path " and attaches the file, the same way the
    // file picker does.
    private void InsertMention(PromptViewModel viewModel, string relativePath)
    {
        if (_activeTrigger is not { } trigger)
        {
            return;
        }

        var (text, caret) = MentionTriggerDetector.Insert(_prompt.Text ?? string.Empty, _prompt.CaretIndex, trigger, relativePath);
        _prompt.Text = text;
        _prompt.CaretIndex = caret;

        _activeTrigger = null;
        viewModel.AttachMentionedFile(relativePath);
    }
}

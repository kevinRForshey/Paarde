using Avalonia.Controls;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// The docked Prompt tab. Unlike PromptView (a page that resolves its own PromptViewModel), its
// DataContext comes from AssistantPanelControl (AssistantPanel.Compose). Switching tabs tears the
// control down and clears DataContext before the TextBox's last TextChanged, so the mention input
// reads DataContext each time and does nothing without one.
public partial class ComposePanelControl : UserControl
{
    public ComposePanelControl()
    {
        InitializeComponent();
        _ = new PromptMentionInput(PromptTextBox, MentionListBox, SuggestedRelevantFilesListBox, () => DataContext as PromptViewModel);
    }

    // A ScrollViewer gives its content unlimited height, so the prompt box's * row would only get
    // its minimum; holding RootGrid at the viewport's height lets it fill a tall panel.
    private void OnRootScrollViewerSizeChanged(object? sender, SizeChangedEventArgs e) =>
        RootGrid.MinHeight = Math.Max(0, e.NewSize.Height - RootGrid.Margin.Top - RootGrid.Margin.Bottom);

    private void OnAgentOutputTextChanged(object? sender, TextChangedEventArgs e) => PromptMentionInput.PinToEnd(sender);
}

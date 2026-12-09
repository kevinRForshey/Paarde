using Avalonia.Controls;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

public partial class PromptView : UserControl
{
    public PromptView()
    {
        ViewModel = App.GetService<PromptViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
        _ = new PromptMentionInput(PromptTextBox, MentionListBox, SuggestedRelevantFilesListBox, () => ViewModel);
    }

    public PromptViewModel ViewModel
    {
        get;
    }

    private void OnAgentOutputTextChanged(object? sender, TextChangedEventArgs e) => PromptMentionInput.PinToEnd(sender);
}

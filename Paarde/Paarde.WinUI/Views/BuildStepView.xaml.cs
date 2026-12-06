using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// The guided flow's Build step - port of Paarde.Avalonia's BuildStepView.
public sealed partial class BuildStepView : Page
{
    public BuildStepViewModel ViewModel
    {
        get;
    }

    public BuildStepView()
    {
        ViewModel = App.GetService<BuildStepViewModel>();
        InitializeComponent();
    }

    // Keep the newest agent output in view while it runs.
    private void OnOutputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectionStart = box.Text.Length;
        }
    }
}

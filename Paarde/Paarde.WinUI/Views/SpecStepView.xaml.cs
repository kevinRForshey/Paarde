using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// The guided flow's Spec step - port of Paarde.Avalonia's SpecStepView.
public sealed partial class SpecStepView : Page
{
    public SpecStepViewModel ViewModel
    {
        get;
    }

    public SpecStepView()
    {
        ViewModel = App.GetService<SpecStepViewModel>();
        InitializeComponent();
    }

    // Keep the newest agent output in view while the spec is drafted.
    private void OnOutputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectionStart = box.Text.Length;
        }
    }
}

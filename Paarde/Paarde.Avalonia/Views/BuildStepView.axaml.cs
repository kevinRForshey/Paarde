using Avalonia.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// The guided flow's Build step page (request, live agent output, and the proposed changes).
public partial class BuildStepView : UserControl
{
    public BuildStepViewModel ViewModel
    {
        get;
    }

    public BuildStepView()
    {
        ViewModel = App.GetService<BuildStepViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }

    private void OnOutputTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.CaretIndex = box.Text?.Length ?? 0;
        }
    }
}

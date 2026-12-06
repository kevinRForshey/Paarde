using Avalonia.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// The guided flow's Spec step page.
public partial class SpecStepView : UserControl
{
    public SpecStepViewModel ViewModel
    {
        get;
    }

    public SpecStepView()
    {
        ViewModel = App.GetService<SpecStepViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }
}

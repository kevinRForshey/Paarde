using Avalonia.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// Epic 35 R5: the flow's Test step.
public partial class TestView : UserControl
{
    public TestViewModel ViewModel
    {
        get;
    }

    public TestView()
    {
        ViewModel = App.GetService<TestViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }
}

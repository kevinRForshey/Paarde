using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// Epic 35 R5: the flow's Test step - port of Paarde.Avalonia's TestView.
public sealed partial class TestView : Page
{
    public TestViewModel ViewModel
    {
        get;
    }

    public TestView()
    {
        ViewModel = App.GetService<TestViewModel>();
        InitializeComponent();
    }
}

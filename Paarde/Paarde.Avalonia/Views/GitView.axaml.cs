using Avalonia.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// Epic 35 R6: the flow's Git step.
public partial class GitView : UserControl
{
    public GitViewModel ViewModel
    {
        get;
    }

    public GitView()
    {
        ViewModel = App.GetService<GitViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }
}

using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// Epic 35 R6: the flow's Git step - port of Paarde.Avalonia's GitView.
public sealed partial class GitView : Page
{
    public GitViewModel ViewModel
    {
        get;
    }

    public GitView()
    {
        throw new InvalidOperationException("Deliberate break: checks the --smoke run fails CI.");
#pragma warning disable CS0162
        ViewModel = App.GetService<GitViewModel>();
        InitializeComponent();
    }
}

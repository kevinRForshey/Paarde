using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels.Workbench;
using Paarde.WinUI.ViewModels;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class StatusBar : UserControl
{
    public StatusBar()
    {
        InitializeComponent();
    }

    // Set by ShellView before the bar loads; x:Bind reads it on Loading.
    public ShellViewModel ViewModel { get; set; } = null!;

    // The Problems window's badge says "2 errors"; the status bar shows the same words (R7.3).
    public ToolWindowViewModel? ProblemsWindow => ViewModel?.Layout.Find(ToolWindowCatalog.Problems);

    private void OnProblemsClick(object sender, RoutedEventArgs e) => ViewModel.Layout.Open(ToolWindowCatalog.Problems);

    private void OnChangesClick(object sender, RoutedEventArgs e) => ViewModel.Layout.Open(ToolWindowCatalog.Git);

    private void OnRunClick(object sender, RoutedEventArgs e) => ViewModel.Layout.Open(ToolWindowCatalog.Run);
}

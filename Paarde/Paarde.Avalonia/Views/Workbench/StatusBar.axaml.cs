using Avalonia.Controls;
using Avalonia.Interactivity;
using Paarde.Avalonia.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class StatusBar : UserControl
{
    public StatusBar() => InitializeComponent();

    // The Problems window's badge says "2 errors"; the status bar shows the same words.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ProblemsButton.DataContext = Layout?.Find(ToolWindowCatalog.Problems);
    }

    private WorkbenchLayoutViewModel? Layout => (DataContext as ShellViewModel)?.Layout;

    private void OnProblemsClick(object? sender, RoutedEventArgs e) => Layout?.Open(ToolWindowCatalog.Problems);

    private void OnChangesClick(object? sender, RoutedEventArgs e) => Layout?.Open(ToolWindowCatalog.Git);

    private void OnRunClick(object? sender, RoutedEventArgs e) => Layout?.Open(ToolWindowCatalog.Run);
}

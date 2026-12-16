using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class ProjectToolWindow : UserControl
{
    public ProjectToolWindow()
    {
        ViewModel = App.GetService<ExplorerTreeViewModel>();
        InitializeComponent();
    }

    public ExplorerTreeViewModel ViewModel
    {
        get;
    }

    // The tree is built the first time the window shows, not when the app starts (T20).
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.LoadAsync();
        }
        // Boundary: async void; a corrupt settings file leaves the tree empty, as Explorer does.
        catch (Exception ex)
        {
            App.GetService<ILogger<ProjectToolWindow>>().LogError(ex, "Failed to load the project tree.");
        }
    }

    // R6.3: a file chosen by the user opens as a tab, which comes forward. ItemInvoked covers a
    // click and Enter.
    private void OnItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is FileTreeNodeViewModel { IsDirectory: false } node)
        {
            App.GetService<WorkbenchDocumentsViewModel>().OpenFile(node.FullPath);
        }
    }
}

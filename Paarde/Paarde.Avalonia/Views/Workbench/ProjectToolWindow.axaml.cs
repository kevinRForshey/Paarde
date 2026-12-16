using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class ProjectToolWindow : UserControl
{
    public ProjectToolWindow() => InitializeComponent();

    // The tree is built the first time the window shows, not when the app starts (T20).
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LoadTree();
    }

    private async void LoadTree()
    {
        try
        {
            if (DataContext is ExplorerTreeViewModel tree)
            {
                await tree.LoadAsync();
            }
        }
        // Boundary: async void; a corrupt settings file leaves the tree empty, as Explorer does.
        catch (Exception ex)
        {
            App.GetService<ILogger<ProjectToolWindow>>().LogError(ex, "Failed to load the project tree.");
        }
    }

    // A file chosen by the user opens in the Explorer tab, which comes forward (R6.3). Selecting
    // the node alone isn't enough: the Explorer page may not be open yet.
    private void OnTreeTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control source
            && source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is FileTreeNodeViewModel { IsDirectory: false } node)
        {
            OpenFile(node);
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ProjectTree.SelectedItem is FileTreeNodeViewModel { IsDirectory: false } node)
        {
            OpenFile(node);
            e.Handled = true;
        }
    }

    private static void OpenFile(FileTreeNodeViewModel node) =>
        App.GetService<WorkbenchDocumentsViewModel>().OpenToolPage(typeof(ExplorerViewModel), node.FullPath);
}

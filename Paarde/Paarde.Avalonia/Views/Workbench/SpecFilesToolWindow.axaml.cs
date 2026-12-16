using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class SpecFilesToolWindow : UserControl
{
    public SpecFilesToolWindow() => InitializeComponent();

    // A file chosen by the user (not one the task editor selected to stay in sync) brings the task
    // editor forward. Selecting the node already opened the file (SpecTodoFilesViewModel).
    private void OnTreeTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control source
            && source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is SpecFileNodeViewModel { IsFile: true })
        {
            ShowTaskEditor();
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SpecFilesTree.SelectedItem is SpecFileNodeViewModel { IsFile: true })
        {
            ShowTaskEditor();
            e.Handled = true;
        }
    }

    private static void ShowTaskEditor()
    {
        App.GetService<WorkbenchDocumentsViewModel>().ShowSpecTaskEditor();
    }
}

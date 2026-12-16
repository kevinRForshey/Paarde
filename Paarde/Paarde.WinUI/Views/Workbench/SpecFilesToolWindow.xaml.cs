using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class SpecFilesToolWindow : UserControl
{
    public SpecFilesToolWindow()
    {
        ViewModel = App.GetService<SpecTodoViewModel>();
        InitializeComponent();
    }

    public SpecTodoViewModel ViewModel
    {
        get;
    }

    // A file chosen by the user (not one the task editor selected to stay in sync) brings the task
    // editor forward. Selecting the node already opened the file (SpecTodoFilesViewModel).
    private void OnItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is SpecFileNodeViewModel { IsFile: true })
        {
            App.GetService<WorkbenchDocumentsViewModel>().ShowSpecTaskEditor();
        }
    }
}

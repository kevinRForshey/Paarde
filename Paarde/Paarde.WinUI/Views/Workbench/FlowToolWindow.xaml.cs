using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class FlowToolWindow : UserControl
{
    public FlowToolWindow()
    {
        ViewModel = App.GetService<FlowTreeViewModel>();
        InitializeComponent();
    }

    public FlowTreeViewModel ViewModel
    {
        get;
    }

    // R5.2.2: ItemInvoked covers a click on the row and Enter; the expander chevron toggles only.
    // A blocked step's command refuses by itself (CanExecute), so a dimmed row does nothing.
    private void OnItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is FlowTreeNode { IsEnabled: true, ActivateCommand: { } command } && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}

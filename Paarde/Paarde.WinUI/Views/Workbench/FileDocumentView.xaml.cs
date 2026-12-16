using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class FileDocumentView : UserControl
{
    public FileDocumentView(FileDocument document)
    {
        Document = document;
        InitializeComponent();
        FileEditor.ShortcutForwarded += OnEditorShortcutForwarded;
    }

    public FileDocument Document
    {
        get;
    }

    // The editor control lets go of its file when unloaded (ExplorerFileTabControl's Unloaded), and
    // moving the view between the tab groups' panels unloads it - so it takes the file back on
    // every load, not once.
    private void OnLoaded(object sender, RoutedEventArgs e) => FileEditor.ShowTab(Document.Tab);

    // Keys the editor's WebView2 swallowed (CodeEditor.ShortcutForwarded): the shell's
    // accelerators never see them, so they're replayed here, as ExplorerView does.
    private static void OnEditorShortcutForwarded(string gesture)
    {
        var documents = App.GetService<WorkbenchDocumentsViewModel>();
        switch (gesture)
        {
            case "Ctrl+P":
                App.GetService<QuickOpenViewModel>().OpenCommand.Execute(null);
                break;

            case "Ctrl+Shift+P":
                App.GetService<CommandPaletteViewModel>().OpenCommand.Execute(null);
                break;

            case "Ctrl+Shift+O":
                App.GetService<SymbolQuickPickViewModel>().OpenCommand.Execute(null);
                break;

            // R6.5: the tab switcher.
            case "Ctrl+Tab" when documents.IsSwitcherOpen:
                documents.AdvanceSwitcher();
                break;

            case "Ctrl+Tab":
                documents.OpenSwitcher();
                break;

            case "CtrlReleased" when documents.IsSwitcherOpen:
                documents.CommitSwitcher();
                break;
        }
    }
}

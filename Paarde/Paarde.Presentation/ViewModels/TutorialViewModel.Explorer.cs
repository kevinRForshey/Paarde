using System.ComponentModel;

using Paarde.Core.ViewModels;

namespace Paarde.Presentation.ViewModels;

// The review's link to the Explorer page, whose focused tab picks the file the review shows.
public partial class TutorialViewModel
{
    private ExplorerViewModel? _explorer;

    // Explorer's own tabs are now the single place a file's content/diff lives (no second
    // tab strip here - see the removed OpenTabs) - Selected just mirrors whichever of those tabs is
    // currently focused. AttachExplorer (called by ExplorerViewModel's own constructor) breaks
    // what would otherwise be a constructor-injection cycle
    // (ExplorerViewModel -> AssistantPanelViewModel -> TutorialViewModel -> ExplorerViewModel), same
    // shape as Epic 24's AttachCommandPalette/AttachQuickOpen.
    public void AttachExplorer(ExplorerViewModel explorer)
    {
        if (_explorer is not null)
        {
            _explorer.PropertyChanged -= OnExplorerPropertyChanged;
        }

        _explorer = explorer;
        _explorer.PropertyChanged += OnExplorerPropertyChanged;
        NotifySelectionChanged();
    }

    // specs/passenger-style-shell T20: the Explorer page is a tab that can be closed. A closed page
    // must stop choosing the review's file, or a new result would select through its stale tabs.
    public void DetachExplorer(ExplorerViewModel explorer)
    {
        if (!ReferenceEquals(_explorer, explorer))
        {
            return;
        }

        explorer.PropertyChanged -= OnExplorerPropertyChanged;
        _explorer = null;
        NotifySelectionChanged();
    }

    private void OnExplorerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExplorerViewModel.SelectedTab))
        {
            NotifySelectionChanged();
        }
    }

    // Explorer's focused tab wins when it holds a proposed change. Otherwise the file list's own
    // selection is used: ExplorerViewModel is transient and only exists once the Explorer page has
    // been opened, so without this fallback the guided flow's Build step (which never opens
    // Explorer) could never show a file's step cards (specs/enforced-code-review T22).
    public ProposedFileChangeViewModel? Selected =>
        _explorer?.SelectedTab?.PendingChange
        ?? (SelectedFileListItem is { } item && Files.Contains(item) ? item : null);

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasFilesButNoneSelected));
        RefineSelectedFileCommand.NotifyCanExecuteChanged();
    }
}

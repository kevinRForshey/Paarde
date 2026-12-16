using System.ComponentModel;

using Paarde.Core.ViewModels;

namespace Paarde.Presentation.ViewModels;

// The review's link to the open files, whose selected tab picks the file the review shows.
public partial class TutorialViewModel
{
    private OpenFilesViewModel? _openFiles;

    // The open files' tabs are the one place a file's content and diff live, so Selected mirrors
    // whichever of them is selected. specs/passenger-style-shell T22 follow-up: this used to follow
    // the Explorer page's tabs, so it only worked while that page was open; the open files are a
    // singleton now (the centre tabs, and WinUI's Explorer page). OpenFilesViewModel calls this from
    // its constructor, which breaks what would otherwise be a constructor-injection cycle
    // (OpenFilesViewModel -> TutorialViewModel -> OpenFilesViewModel).
    public void AttachOpenFiles(OpenFilesViewModel openFiles)
    {
        if (_openFiles is not null)
        {
            _openFiles.PropertyChanged -= OnOpenFilesPropertyChanged;
        }

        _openFiles = openFiles;
        _openFiles.PropertyChanged += OnOpenFilesPropertyChanged;
        NotifySelectionChanged();
    }

    private void OnOpenFilesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenFilesViewModel.SelectedTab))
        {
            NotifySelectionChanged();
        }
    }

    // The selected tab wins when it holds one of this result's proposed changes; a tab kept open
    // from an earlier run doesn't. Otherwise the file list's own selection is used, so the Build
    // step's list works with no tab selected (specs/enforced-code-review T22).
    public ProposedFileChangeViewModel? Selected =>
        _openFiles?.SelectedTab?.PendingChange is { } change && Files.Contains(change)
            ? change
            : SelectedFileListItem is { } item && Files.Contains(item) ? item : null;

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasFilesButNoneSelected));
        RefineSelectedFileCommand.NotifyCanExecuteChanged();
    }
}

using System.Collections.ObjectModel;
using System.Collections.Specialized;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;

using Paarde.Core.Models;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell T21 (R6.3): open files are centre tabs. OpenFilesViewModel holds the
// files; this keeps one FileDocument per open file, in the order they opened, after the step and
// tools tabs that were already there. Ctrl+Tab switches between all the tabs by recent use.
public sealed partial class WorkbenchDocumentsViewModel
{
    // Most recently selected first, for Ctrl+Tab.
    private readonly List<WorkbenchDocument> _recent = [];

    public OpenFilesViewModel? Files { get; }

    [ObservableProperty]
    private bool isSwitcherOpen;

    public ObservableCollection<WorkbenchDocument> SwitcherItems { get; } = [];

    [ObservableProperty]
    private WorkbenchDocument? switcherHighlighted;

    // Opens a file as a tab (or selects its tab), with the caret at position when there is one.
    public void OpenFile(string filePath, LspPosition? position = null)
    {
        if (Files is null)
        {
            OpenToolPage(typeof(ExplorerViewModel), position is null ? filePath : new LspLocation(filePath, position));
            return;
        }

        if (position is null)
        {
            Files.Open(filePath);
        }
        else
        {
            Files.NavigateToLocation(new LspLocation(filePath, position));
        }
    }

    // Quick Open and Spec ToDo still "navigate to Explorer" with a file; that now opens the file.
    private bool TryOpenFileFor(Type pageViewModel, object? parameter)
    {
        if (Files is null || pageViewModel != typeof(ExplorerViewModel))
        {
            return false;
        }

        switch (parameter)
        {
            case string path when File.Exists(path):
                OpenFile(path);
                return true;
            case LspLocation location when File.Exists(location.FilePath):
                OpenFile(location.FilePath, location.Position);
                return true;
        }

        // T22 (R2.2): with no file, "Explorer" is the Project tool window; the page is retired
        // where a shell docks tool windows (Avalonia). WinUI, with no listener, still opens it.
        if (ToolWindowRequested is { } requested)
        {
            requested(ToolWindowCatalog.Project);
            return true;
        }

        return false;
    }

    // Asks the shell to open a tool window (a ToolWindowCatalog id). The shell's layout owns them,
    // and it looks up these documents itself, so this is an event rather than a dependency.
    public event Action<string>? ToolWindowRequested;

    // The file's tab, in either group.
    public FileDocument? DocumentFor(OpenFileTabViewModel tab) =>
        Documents.Concat(SplitDocuments).OfType<FileDocument>().FirstOrDefault(d => ReferenceEquals(d.Tab, tab));

    private void AttachFiles(OpenFilesViewModel files)
    {
        foreach (var tab in files.OpenTabs)
        {
            AddFileDocument(tab);
        }

        files.OpenTabs.CollectionChanged += OnOpenTabsChanged;
        files.ShowRequested += tab =>
        {
            if (DocumentFor(tab) is { } document)
            {
                Activate(document);
            }
        };
    }

    private void OnOpenTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var document in Documents.Concat(SplitDocuments).OfType<FileDocument>().ToList())
            {
                RemoveFileDocument(document);
            }

            return;
        }

        foreach (OpenFileTabViewModel tab in e.OldItems ?? Array.Empty<OpenFileTabViewModel>())
        {
            if (DocumentFor(tab) is { } document)
            {
                RemoveFileDocument(document);
            }
        }

        foreach (OpenFileTabViewModel tab in e.NewItems ?? Array.Empty<OpenFileTabViewModel>())
        {
            if (DocumentFor(tab) is null)
            {
                AddFileDocument(tab);
            }
        }
    }

    // The file is closed already (OpenFilesViewModel asked about unsaved edits); this drops its tab.
    private void RemoveFileDocument(FileDocument document)
    {
        if (!TakeOut(document))
        {
            return;
        }

        document.PropertyChanged -= OnFileDocumentPropertyChanged;
        document.Detach();
        _recent.Remove(document);
        DocumentClosed?.Invoke(this, document);
    }

    // Closing a file tab closes the file, which asks first when it has unsaved edits.
    private async void CloseFile(FileDocument document)
    {
        try
        {
            await Files!.CloseAsync(document.Tab);
        }
        // Boundary: a dialog or language-server failure leaves the tab open rather than ending the app.
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not close {FilePath}.", document.Tab.FilePath);
        }
    }

    private void OnSelectedForFiles(WorkbenchDocument value)
    {
        _recent.Remove(value);
        _recent.Insert(0, value);

        if (value is FileDocument file && Files is not null)
        {
            Files.SelectedTab = file.Tab;
        }
    }

    // Brings a tab forward in whichever group it's in.
    public void Activate(WorkbenchDocument document)
    {
        if (SplitDocuments.Contains(document))
        {
            SplitSelected = document;
        }
        else if (Documents.Contains(document))
        {
            Selected = document;
        }
    }

    // Ctrl+Tab: the first press highlights the tab used before this one.
    public void OpenSwitcher()
    {
        SwitcherItems.Clear();
        foreach (var document in _recent.Where(d => Documents.Contains(d) || SplitDocuments.Contains(d)))
        {
            SwitcherItems.Add(document);
        }

        if (SwitcherItems.Count < 2)
        {
            return;
        }

        SwitcherHighlighted = SwitcherItems[1];
        IsSwitcherOpen = true;
    }

    public void AdvanceSwitcher()
    {
        if (!IsSwitcherOpen || SwitcherItems.Count == 0)
        {
            return;
        }

        var index = SwitcherHighlighted is null ? -1 : SwitcherItems.IndexOf(SwitcherHighlighted);
        SwitcherHighlighted = SwitcherItems[(index + 1) % SwitcherItems.Count];
    }

    public void CommitSwitcher()
    {
        if (!IsSwitcherOpen)
        {
            return;
        }

        IsSwitcherOpen = false;
        if (SwitcherHighlighted is { } document)
        {
            Activate(document);
        }

        SwitcherHighlighted = null;
    }

    public void CancelSwitcher()
    {
        IsSwitcherOpen = false;
        SwitcherHighlighted = null;
    }
}

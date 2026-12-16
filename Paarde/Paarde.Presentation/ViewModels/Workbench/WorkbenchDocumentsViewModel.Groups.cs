using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell T21 follow-up: pinned and split file tabs. A file's tab can move to a
// second group on the right (Split right) and back (Move to left group); the right group shows
// only while it has a tab. Pinned files sit first in their group, after the step tab on the left.
// OpenFilesViewModel owns the groups (PrimaryGroupTabs/SecondaryGroupTabs, which WinUI's Explorer
// page shows); this follows each file's FileDocument.IsPinned/IsInSplit to keep the tabs matching.
public sealed partial class WorkbenchDocumentsViewModel
{
    // The right-hand group: file tabs only.
    public ObservableCollection<WorkbenchDocument> SplitDocuments { get; } = [];

    // The tab showing in the right-hand group; null when it's empty.
    [ObservableProperty]
    private WorkbenchDocument? splitSelected;

    public bool HasSplit => SplitDocuments.Count > 0;

    partial void OnSplitSelectedChanged(WorkbenchDocument? value)
    {
        // A tab strip clears its selection while it moves or removes the selected tab.
        if (value is null)
        {
            if (SplitDocuments.Count > 0)
            {
                SplitSelected = SplitDocuments[0];
            }

            return;
        }

        OnSelectedForFiles(value);
    }

    private void AddFileDocument(OpenFileTabViewModel tab)
    {
        var document = new FileDocument(tab, Files!.Tree.ProjectFolder);
        document.PropertyChanged += OnFileDocumentPropertyChanged;
        if (document.IsInSplit)
        {
            Place(SplitDocuments, document);
            SplitSelected ??= document;
        }
        else
        {
            Place(Documents, document);
        }
    }

    private void OnFileDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not FileDocument document)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(FileDocument.IsInSplit):
                MoveToGroup(document);
                break;
            case nameof(FileDocument.IsPinned) when document.IsPinned:
                MoveAfterPinned(document);
                break;
        }
    }

    // Moves the tab into the group its file is in now, and brings it forward there.
    private void MoveToGroup(FileDocument document)
    {
        var target = document.IsInSplit ? SplitDocuments : Documents;
        if (target.Contains(document) || !TakeOut(document))
        {
            return;
        }

        Place(target, document);
        Activate(document);
        OnPropertyChanged(nameof(HasSplit));
    }

    // Pinning moves a tab to just after the other pinned tabs in its group; unpinning leaves it.
    private void MoveAfterPinned(FileDocument document)
    {
        var group = SplitDocuments.Contains(document) ? SplitDocuments : Documents;
        var current = group.IndexOf(document);
        var target = FirstFileIndex(group) + group.OfType<FileDocument>().Count(d => d.IsPinned && !ReferenceEquals(d, document));
        if (current < 0 || current <= target)
        {
            return;
        }

        var wasActive = ReferenceEquals(Selected, document) || ReferenceEquals(SplitSelected, document);
        group.Move(current, target);
        if (wasActive)
        {
            Activate(document);
        }
    }

    // Takes a file's tab out of its group. The group's selection moves to the left neighbour (the
    // step tab is always there on the left; the right group may empty). False when it wasn't there.
    private bool TakeOut(FileDocument document)
    {
        var index = Documents.IndexOf(document);
        if (index >= 0)
        {
            var wasSelected = ReferenceEquals(Selected, document);
            Documents.RemoveAt(index);
            if (wasSelected)
            {
                Selected = Documents[index - 1];
            }

            return true;
        }

        index = SplitDocuments.IndexOf(document);
        if (index < 0)
        {
            return false;
        }

        var wasSplitSelected = ReferenceEquals(SplitSelected, document);
        SplitDocuments.RemoveAt(index);
        if (wasSplitSelected || SplitDocuments.Count == 0)
        {
            SplitSelected = SplitDocuments.Count == 0 ? null : SplitDocuments[Math.Max(0, index - 1)];
        }

        OnPropertyChanged(nameof(HasSplit));
        return true;
    }

    // A pinned tab goes after the group's pinned tabs, anything else at the end.
    private void Place(ObservableCollection<WorkbenchDocument> group, FileDocument document)
    {
        if (document.IsPinned)
        {
            group.Insert(FirstFileIndex(group) + group.OfType<FileDocument>().Count(d => d.IsPinned), document);
        }
        else
        {
            group.Add(document);
        }

        OnPropertyChanged(nameof(HasSplit));
    }

    // The step tab stays first on the left.
    private int FirstFileIndex(ObservableCollection<WorkbenchDocument> group) => ReferenceEquals(group, Documents) ? 1 : 0;
}

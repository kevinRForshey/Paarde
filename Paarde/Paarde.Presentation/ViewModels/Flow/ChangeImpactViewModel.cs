using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/spec-closed-loop R3.4, R3.5: what approving the changed requirements touches. The changed, new
// and removed requirements with their old and new text; the done tasks they affect, each ticked to be
// reopened; and new requirements no task covers yet.
public sealed partial class ChangeImpactViewModel : ObservableObject
{
    public const string NotRecorded = "(previous text not recorded)";

    private readonly DateOnly _date;

    public ChangeImpactViewModel(
        IReadOnlyList<RequirementChange> changes,
        IReadOnlyList<AffectedTask> affected,
        TaskIdAssigner taskIds,
        IReadOnlyCollection<string> uncovered,
        DateOnly date)
    {
        _date = date;
        Changes = changes.Select(c => new RequirementChangeRow(c)).ToList();
        foreach (var task in affected)
        {
            if (taskIds.IdOf(task.Task) is not { } id)
            {
                continue;
            }

            var row = new AffectedTaskRow(id, task.Task, task.ChangedIds, changes);
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AffectedTaskRow.IsSelected))
                {
                    NotifyCountChanged();
                }
            };
            Tasks.Add(row);
        }

        var uncoveredSet = new HashSet<string>(uncovered, StringComparer.OrdinalIgnoreCase);
        NotPlanned = changes.Where(c => c.Kind == RequirementChangeKind.Added && uncoveredSet.Contains(c.Id))
            .Select(c => c.Id)
            .ToList();
    }

    public IReadOnlyList<RequirementChangeRow> Changes { get; }

    public ObservableCollection<AffectedTaskRow> Tasks { get; } = [];

    // R3.5: a reminder only; nothing is added to tasks.md.
    public IReadOnlyList<string> NotPlanned { get; }

    public bool HasTasks => Tasks.Count > 0;

    public bool HasNotPlanned => NotPlanned.Count > 0;

    public string NotPlannedText => "Not planned yet: " + string.Join(", ", NotPlanned) +
                                    ". No task covers " + (NotPlanned.Count == 1 ? "it" : "them") + " yet.";

    public string Summary
    {
        get
        {
            var counts = new[]
                {
                    (RequirementChangeKind.Changed, "changed"),
                    (RequirementChangeKind.Added, "new"),
                    (RequirementChangeKind.Removed, "removed"),
                }
                .Select(k => (Count: Changes.Count(c => c.Change.Kind == k.Item1), Word: k.Item2))
                .Where(k => k.Count > 0)
                .Select(k => $"{k.Count} {k.Word}");
            var tasks = Tasks.Count switch
            {
                0 => "No done task refers to them.",
                1 => "1 done task refers to them.",
                _ => $"{Tasks.Count} done tasks refer to them.",
            };
            return $"Requirements since the last approval: {string.Join(", ", counts)}. {tasks}";
        }
    }

    public int SelectedCount => Tasks.Count(t => t.IsSelected);

    // R3.4: the primary button. With nothing to reopen, it's a plain approval.
    public string ReopenButtonText => SelectedCount switch
    {
        0 => "Approve",
        1 => "Reopen 1 task and approve",
        var n => $"Reopen {n} tasks and approve",
    };

    // The dated note each ticked task gets (R3.7), by task ID.
    public IReadOnlyDictionary<string, string> NotesById() =>
        Tasks.Where(t => t.IsSelected).ToDictionary(t => t.Id, t => RequirementDiff.ReopenedNote(_date, t.Changes));

    private void NotifyCountChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(ReopenButtonText));
    }
}

public sealed class RequirementChangeRow(RequirementChange change)
{
    public RequirementChange Change { get; } = change;

    public string Id => Change.Id;

    public string KindText => Change.Kind switch
    {
        RequirementChangeKind.Added => "New",
        RequirementChangeKind.Removed => "Removed",
        _ => "Changed",
    };

    public bool HasOldText => Change.Kind != RequirementChangeKind.Added;

    public bool HasNewText => Change.Kind != RequirementChangeKind.Removed;

    public string OldText => string.IsNullOrEmpty(Change.OldText) ? ChangeImpactViewModel.NotRecorded : Change.OldText;

    public string NewText => Change.NewText ?? string.Empty;

    // NFR-6
    public string AccessibleName => Change.Kind switch
    {
        RequirementChangeKind.Added => $"{Id} new: {NewText}",
        RequirementChangeKind.Removed => $"{Id} removed. It said: {OldText}",
        _ => $"{Id} changed from: {OldText}. To: {NewText}",
    };
}

public sealed partial class AffectedTaskRow : ObservableObject
{
    public AffectedTaskRow(string id, SpecItem task, IReadOnlyList<string> changedIds, IReadOnlyList<RequirementChange> changes)
    {
        Id = id;
        Title = SpecBuildContext.DisplayTitle(task.Title);
        ChangedIds = changedIds;
        Changes = changes.Where(c => changedIds.Contains(c.Id, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    public string Id { get; }

    public string Title { get; }

    public IReadOnlyList<string> ChangedIds { get; }

    public IReadOnlyList<RequirementChange> Changes { get; }

    // R3.4: checked by default.
    [ObservableProperty]
    private bool isSelected = true;

    public string Label => $"{Id} {Title}";

    // "R1.1 changed", "R1.1 changed; R2 removed": the note's reason, without the date.
    public string ReasonText
    {
        get
        {
            var note = RequirementDiff.ReopenedNote(DateOnly.MinValue, Changes);
            return note[(note.IndexOf('—') + 2)..^2];
        }
    }

    public string AccessibleName => $"Reopen {Label}. Because {ReasonText}.";
}

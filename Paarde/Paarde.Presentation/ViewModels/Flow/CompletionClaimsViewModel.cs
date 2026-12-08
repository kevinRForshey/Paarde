using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// One task the agent says it finished, pre-checked; the user can untick it before Mark done.
public sealed partial class ClaimRow(BuildTask task) : ObservableObject
{
    [ObservableProperty]
    private bool isConfirmed = true;

    public string Id => task.Id;

    public string Title => task.Title;

    public string CoversText => task.CoversText;

    public bool HasCovers => task.HasCovers;
}

// specs/sdd-workflow T21 (R6.3–R6.5): the Test step's "The agent says it finished:" list. Built
// from the last run's completedTasks IDs; IDs that don't name an open task are dropped. Nothing is
// ticked until the user presses Mark done (R6.4); Dismiss drops the list without ticking.
public sealed partial class CompletionClaimsViewModel : ObservableObject
{
    public const string Heading = "The agent says it finished:";

    public const string ChecksFailedWarning = "Some checks failed, so these may not really be done. You can still mark them.";

    private readonly IFlowSpecSource _spec;
    private IReadOnlyList<string>? _loadedFrom;

    public CompletionClaimsViewModel(IFlowSpecSource spec)
    {
        _spec = spec;
        Claims.CollectionChanged += (_, _) => Notify();
    }

    // Raised when the list is loaded, a row is (un)ticked, or the list is resolved.
    public event EventHandler? Changed;

    public ObservableCollection<ClaimRow> Claims { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending), nameof(ShowCard))]
    private bool isResolved;

    // What happened, after Mark done or Dismiss ("Marked 2 tasks done.").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCard))]
    private string? resultText;

    // R6.5: set by the Test step when a check failed.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChecksFailedWarning))]
    private bool checksFailed;

    // The user still has to confirm or dismiss the list (R6.4).
    public bool IsPending => Claims.Count > 0 && !IsResolved;

    public bool ShowCard => IsPending || ResultText is not null;

    public bool ShowChecksFailedWarning => ChecksFailed && IsPending;

    public int ConfirmedCount => Claims.Count(c => c.IsConfirmed);

    public string MarkDoneLabel => ConfirmedCount switch
    {
        0 => "Mark done",
        1 => "Mark 1 task done",
        var n => $"Mark {n} tasks done",
    };

    // Loads the claims from a run's completedTasks. The same list isn't loaded twice, so a
    // dismissed or confirmed list stays resolved when you come back to Test.
    public void Load(IReadOnlyList<string> completedTasks)
    {
        if (ReferenceEquals(completedTasks, _loadedFrom))
        {
            return;
        }

        _loadedFrom = completedTasks;
        foreach (var row in Claims)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Claims.Clear();
        foreach (var task in _spec.ResolveTasks(completedTasks))
        {
            var row = new ClaimRow(task);
            row.PropertyChanged += OnRowChanged;
            Claims.Add(row);
        }

        ResultText = null;
        IsResolved = false;
        Notify();
    }

    private bool CanMarkDone() => IsPending && ConfirmedCount > 0;

    [RelayCommand(CanExecute = nameof(CanMarkDone))]
    private async Task MarkDoneAsync()
    {
        var ids = Claims.Where(c => c.IsConfirmed).Select(c => c.Id).ToList();
        var ticked = await _spec.MarkTasksDoneAsync(ids);
        ResultText = ticked == 0
            ? "Couldn't tick them in the task list. Tick them on the Spec step instead."
            : $"Marked {ticked} task{(ticked == 1 ? "" : "s")} done.";
        IsResolved = true;
        Notify();
    }

    [RelayCommand(CanExecute = nameof(IsPending))]
    private void Dismiss()
    {
        ResultText = "Left the task list as it was.";
        IsResolved = true;
        Notify();
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClaimRow.IsConfirmed))
        {
            Notify();
        }
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(ShowCard));
        OnPropertyChanged(nameof(ShowChecksFailedWarning));
        OnPropertyChanged(nameof(ConfirmedCount));
        OnPropertyChanged(nameof(MarkDoneLabel));
        MarkDoneCommand.NotifyCanExecuteChanged();
        DismissCommand.NotifyCanExecuteChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

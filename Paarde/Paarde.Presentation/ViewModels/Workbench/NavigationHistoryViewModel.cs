using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Workbench;

public enum NavLocationKind
{
    Step,
    Document,
}

// A place Back/Forward can return to: a flow step on the step tab, or another centre tab by id.
public sealed record NavLocation(NavLocationKind Kind, string Key);

// specs/passenger-style-shell R1.3.4: the toolbar's Back/Forward. Records a location whenever the
// step or the selected tab changes (not when the change came from Back/Forward, and not repeats),
// keeps at most 50, and skips places that can't be reached any more (a closed tab, a blocked step).
// Going back to a step uses IFlowCoordinator.GoTo, so the flow's gates still apply.
public sealed partial class NavigationHistoryViewModel : ObservableObject
{
    public const int Capacity = 50;

    private readonly IFlowCoordinator _coordinator;
    private readonly WorkbenchDocumentsViewModel _documents;
    private readonly List<NavLocation> _entries = [];
    private int _index = -1;
    private bool _moving;

    public NavigationHistoryViewModel(IFlowCoordinator coordinator, WorkbenchDocumentsViewModel documents)
    {
        _coordinator = coordinator;
        _documents = documents;
        coordinator.StateChanged += (_, _) => Record();
        coordinator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IFlowCoordinator.ActivePage) or nameof(IFlowCoordinator.CurrentStep))
            {
                Record();
            }
        };
        documents.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkbenchDocumentsViewModel.Selected))
            {
                Record();
            }
        };
        Record();
    }

    public IReadOnlyList<NavLocation> Entries => _entries;

    public NavLocation? Current => _index >= 0 ? _entries[_index] : null;

    public NavLocation Here =>
        _documents.IsStepSelected
            ? new NavLocation(NavLocationKind.Step, (_coordinator.ActivePage?.FlowStep ?? _coordinator.CurrentStep).ToString())
            : new NavLocation(NavLocationKind.Document, _documents.Selected.Id);

    private void Record()
    {
        if (_moving)
        {
            return;
        }

        var here = Here;
        if (Current == here)
        {
            return;
        }

        if (_index < _entries.Count - 1)
        {
            _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
        }

        _entries.Add(here);
        if (_entries.Count > Capacity)
        {
            _entries.RemoveAt(0);
        }

        _index = _entries.Count - 1;
        NotifyCommands();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack() => MoveTo(-1);

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void GoForward() => MoveTo(+1);

    public bool CanGoBack => FindReachable(-1) >= 0;

    public bool CanGoForward => FindReachable(+1) >= 0;

    private void MoveTo(int direction)
    {
        var target = FindReachable(direction);
        if (target < 0)
        {
            return;
        }

        _moving = true;
        try
        {
            Go(_entries[target]);
            _index = target;
        }
        finally
        {
            _moving = false;
        }

        NotifyCommands();
    }

    private int FindReachable(int direction)
    {
        for (var i = _index + direction; i >= 0 && i < _entries.Count; i += direction)
        {
            if (IsReachable(_entries[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsReachable(NavLocation location) => location.Kind switch
    {
        NavLocationKind.Step => Enum.TryParse<FlowStep>(location.Key, out var step)
                                && (step == FlowStep.Done || _coordinator.GetStepState(step) != StepState.Blocked),
        _ => _documents.Documents.Any(d => d.Id == location.Key),
    };

    private void Go(NavLocation location)
    {
        if (location.Kind == NavLocationKind.Document)
        {
            _documents.Selected = _documents.Documents.First(d => d.Id == location.Key);
            return;
        }

        _documents.SelectStep();
        var step = Enum.Parse<FlowStep>(location.Key);
        if (step != FlowStep.Done && (_coordinator.ActivePage?.FlowStep ?? _coordinator.CurrentStep) != step)
        {
            _coordinator.GoTo(step);
        }
    }

    private void NotifyCommands()
    {
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
    }
}

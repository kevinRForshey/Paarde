using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// Epic 35 R2.1: the step rail above the page: Folder → Spec → Implement → Test → Git, with a
// "Run N" loop marker, the folder as context, and the auto-advance notice with Undo.
public sealed partial class FlowRailViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;

    [ObservableProperty]
    private bool isVisible;

    [ObservableProperty]
    private string runText = string.Empty;

    [ObservableProperty]
    private bool showRunText;

    [ObservableProperty]
    private string contextText = string.Empty;

    [ObservableProperty]
    private string? autoAdvanceNotice;

    [ObservableProperty]
    private bool hasAutoAdvanceNotice;

    [ObservableProperty]
    private bool isFinished;

    public ObservableCollection<FlowRailStepViewModel> Steps { get; } = new();

    public FlowRailViewModel(IFlowCoordinator coordinator)
    {
        _coordinator = coordinator;
        foreach (var step in new[] { FlowStep.Folder, FlowStep.Spec, FlowStep.Implement, FlowStep.Test, FlowStep.Git })
        {
            Steps.Add(new FlowRailStepViewModel(step, coordinator));
        }

        coordinator.StateChanged += (_, _) => Refresh();
        coordinator.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    [RelayCommand]
    private void UndoAutoAdvance() => _coordinator.UndoAutoAdvance();

    [RelayCommand]
    private void DismissAutoAdvanceNotice() => _coordinator.DismissAutoAdvanceNotice();

    public void Refresh()
    {
        IsVisible = _coordinator.ActivePage != null;
        RunText = $"Run {_coordinator.RunNumber}";
        ShowRunText = _coordinator.RunNumber > 1;
        var folder = _coordinator.WorkingDirectoryPath;
        ContextText = string.IsNullOrWhiteSpace(folder) ? "No folder open" : Path.GetFileName(folder.TrimEnd('/', '\\'));
        AutoAdvanceNotice = _coordinator.AutoAdvanceNotice;
        HasAutoAdvanceNotice = !string.IsNullOrEmpty(_coordinator.AutoAdvanceNotice);
        IsFinished = _coordinator.CurrentStep == FlowStep.Done;
        foreach (var step in Steps)
        {
            step.Refresh();
        }
    }
}

public sealed partial class FlowRailStepViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;

    [ObservableProperty]
    private StepState state;

    [ObservableProperty]
    private bool isCurrent;

    [ObservableProperty]
    private bool isDone;

    [ObservableProperty]
    private bool isBlocked;

    [ObservableProperty]
    private string toolTip = string.Empty;

    [ObservableProperty]
    private string marker = string.Empty;

    public FlowRailStepViewModel(FlowStep step, IFlowCoordinator coordinator)
    {
        Step = step;
        _coordinator = coordinator;
        Number = (int)step + 1;
        Title = FlowCoordinator.DisplayName(step);
        GoCommand = new RelayCommand(() => _coordinator.GoTo(Step), () => !IsBlocked);
    }

    public FlowStep Step { get; }

    public int Number { get; }

    public string Title { get; }

    public bool IsLast => Step == FlowStep.Git;

    public RelayCommand GoCommand { get; }

    public void Refresh()
    {
        State = _coordinator.GetStepState(Step);
        IsCurrent = State == StepState.Current;
        IsDone = State == StepState.Done || (_coordinator.IsStepDone(Step) && IsCurrent);
        IsBlocked = State == StepState.Blocked;
        Marker = IsDone && !IsCurrent ? "✓" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ToolTip = State switch
        {
            StepState.Blocked => $"{Title}: {_coordinator.GetBlockedReason(Step)}",
            StepState.Done => $"{Title}: done",
            StepState.Current => $"{Title}: you are here",
            _ => $"Go to {Title}",
        };
        GoCommand.NotifyCanExecuteChanged();
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// Epic 35 R2.1: the step map above the page: Project → Spec → Build → Test → Save, the project
// name as context, and, after a loop back, a return arrow under the map:
// "↩ Round 2: fix 2 failed checks".
public sealed partial class FlowRailViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;
    private readonly AgentCostLedger? _ledger;

    [ObservableProperty]
    private bool isVisible;

    // "↩ Round 2: fix 2 failed checks"; empty in round 1.
    [ObservableProperty]
    private string loopText = string.Empty;

    [ObservableProperty]
    private bool showLoop;

    [ObservableProperty]
    private string contextText = string.Empty;

    // specs/ease-of-use R6.3: the project path, plus what the agent cost in it this session.
    [ObservableProperty]
    private string contextToolTip = string.Empty;

    [ObservableProperty]
    private bool isFinished;

    public ObservableCollection<FlowRailStepViewModel> Steps { get; } = new();

    public FlowRailViewModel(IFlowCoordinator coordinator, AgentCostLedger? ledger = null)
    {
        _coordinator = coordinator;
        _ledger = ledger;
        if (ledger is not null)
        {
            ledger.Changed += (_, _) => UpdateContextToolTip();
        }

        foreach (var step in new[] { FlowStep.Folder, FlowStep.Spec, FlowStep.Implement, FlowStep.Test, FlowStep.Git })
        {
            Steps.Add(new FlowRailStepViewModel(step, coordinator));
        }

        coordinator.StateChanged += (_, _) => Refresh();
        coordinator.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public void Refresh()
    {
        IsVisible = _coordinator.ActivePage != null;
        var round = FlowGuideViewModel.RoundTextFor(_coordinator);
        ShowLoop = round.Length > 0;
        LoopText = ShowLoop ? $"↩  {round}" : string.Empty;
        var folder = _coordinator.WorkingDirectoryPath;
        ContextText = string.IsNullOrWhiteSpace(folder) ? "No project open" : Path.GetFileName(folder.TrimEnd('/', '\\'));
        UpdateContextToolTip();
        IsFinished = _coordinator.CurrentStep == FlowStep.Done;
        foreach (var step in Steps)
        {
            step.Refresh();
        }
    }

    private void UpdateContextToolTip()
    {
        var folder = _coordinator.WorkingDirectoryPath ?? string.Empty;
        var cost = _ledger?.ForProject(folder).Display ?? string.Empty;
        ContextToolTip = cost.Length == 0 ? folder : $"{folder}\nThis session: {cost}";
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
    private bool isWaiting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolTipWithShortcut))]
    private string toolTip = string.Empty;

    // specs/ease-of-use R8.2, R8.4: the hover text names the step's Alt+N shortcut. ToolTip stays
    // shortcut-free because it is also the step's accessible name.
    public string ToolTipWithShortcut => $"{ToolTip} (Alt+{Number})";

    [ObservableProperty]
    private string marker = string.Empty;

    // R9.4: Spec's phase progress under its title ("Design · 2/3", "Tasks 3/8"); empty elsewhere.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubText))]
    private string subText = string.Empty;

    public bool HasSubText => SubText.Length > 0;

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
        IsWaiting = State == StepState.Waiting;
        SubText = Step == FlowStep.Spec ? _coordinator.SpecProgress ?? string.Empty : string.Empty;
        Marker = IsDone && !IsCurrent ? "✓" : IsWaiting ? "◷" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ToolTip = State switch
        {
            StepState.Blocked => $"{Title}: {_coordinator.GetBlockedReason(Step)}",
            StepState.Waiting => $"{Title}: {LowerFirst(_coordinator.BuildWaitingReason)}",
            StepState.Done => $"{Title}: done",
            StepState.Current => $"{Title}: you are here",
            _ => $"Go to {Title}",
        };
        GoCommand.NotifyCanExecuteChanged();
    }

    private static string LowerFirst(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : char.ToLowerInvariant(text[0]) + text[1..].TrimEnd('.');
}

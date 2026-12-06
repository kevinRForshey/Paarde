using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// The guidance band under the step rail: which step you're on, one sentence saying what to do on
// this page, and (for steps that have them) the step's own sub-stages with progress.
public sealed partial class FlowGuideViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;
    private IFlowStepPage? _page;

    [ObservableProperty]
    private bool isVisible;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string instruction = string.Empty;

    [ObservableProperty]
    private bool hasSubSteps;

    public ObservableCollection<FlowSubStep> SubSteps { get; } = new();

    // "Start the flow": shown whenever the visible page isn't a flow step (Explorer, Terminal,
    // History, Settings), so the guided flow is always one click away, in either interface mode.
    [ObservableProperty]
    private bool showStartFlow;

    [ObservableProperty]
    private string startFlowLabel = "Start the flow";

    public FlowGuideViewModel(IFlowCoordinator coordinator)
    {
        _coordinator = coordinator;
        coordinator.PropertyChanged += OnCoordinatorPropertyChanged;
        coordinator.StateChanged += (_, _) => Refresh();
        AttachPage(coordinator.ActivePage);
    }

    private void OnCoordinatorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IFlowCoordinator.ActivePage))
        {
            AttachPage(_coordinator.ActivePage);
        }
        else
        {
            Refresh();
        }
    }

    private void AttachPage(IFlowStepPage? page)
    {
        if (!ReferenceEquals(page, _page))
        {
            if (_page != null)
            {
                _page.PropertyChanged -= OnPagePropertyChanged;
            }

            _page = page;
            if (_page != null)
            {
                _page.PropertyChanged += OnPagePropertyChanged;
            }
        }

        Refresh();
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    // Takes you into the flow where you left off: the folder step if no folder is open, a fresh
    // flow if the last one was finished, otherwise the current step.
    [RelayCommand]
    private void StartFlow()
    {
        if (string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath))
        {
            _coordinator.GoTo(FlowStep.Folder);
        }
        else if (_coordinator.CurrentStep == FlowStep.Done)
        {
            _coordinator.StartNewFlow();
        }
        else
        {
            _coordinator.GoTo(_coordinator.CurrentStep);
        }
    }

    private void Refresh()
    {
        IsVisible = _page != null;
        ShowStartFlow = _page is null;
        var inProgress = _coordinator.CurrentStep is > FlowStep.Spec and < FlowStep.Done && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);
        StartFlowLabel = inProgress
            ? $"Continue the flow · {FlowCoordinator.DisplayName(_coordinator.CurrentStep)}"
            : "Start the flow";
        if (_page is null)
        {
            return;
        }

        var finished = _coordinator.CurrentStep == FlowStep.Done;
        Title = finished
            ? "Flow complete"
            : $"Step {(int)_page.FlowStep + 1} of 5 · {FlowCoordinator.DisplayName(_page.FlowStep)}";
        Instruction = _page.FlowInstruction ?? FlowGuidance.DefaultInstruction(finished ? FlowStep.Done : _page.FlowStep);

        var subSteps = _page.FlowSubSteps ?? [];
        if (!subSteps.SequenceEqual(SubSteps))
        {
            SubSteps.Clear();
            foreach (var subStep in subSteps)
            {
                SubSteps.Add(subStep);
            }
        }

        HasSubSteps = SubSteps.Count > 0;
    }
}

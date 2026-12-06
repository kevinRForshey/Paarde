using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// The page header while you're in the flow: a small "Step 2 of 5 · Spec" label, one big sentence
// saying what to do now, one help line, and (after a loop back) "Round 2: fix 2 failed checks".
// Also owns focus mode: IsVisible is true on a flow page, which is when the shell hides its
// toolbar, nav pane and Output dock; ExitFlow leaves for the tools.
public sealed partial class FlowGuideViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;
    private readonly INavigationService _navigationService;
    private IFlowStepPage? _page;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotInFlow))]
    private bool isVisible;

    [ObservableProperty]
    private string stepLabel = string.Empty;

    [ObservableProperty]
    private string headline = string.Empty;

    [ObservableProperty]
    private string helpText = string.Empty;

    [ObservableProperty]
    private bool hasHelpText;

    [ObservableProperty]
    private string roundText = string.Empty;

    [ObservableProperty]
    private bool hasRoundText;

    // "Start the flow": shown whenever the visible page isn't a flow step (Explorer, Terminal,
    // History, Settings), so the guided flow is always one click away, in either interface mode.
    [ObservableProperty]
    private bool showStartFlow;

    [ObservableProperty]
    private string startFlowLabel = "Start the flow";

    public FlowGuideViewModel(IFlowCoordinator coordinator, INavigationService navigationService)
    {
        _coordinator = coordinator;
        _navigationService = navigationService;
        coordinator.PropertyChanged += OnCoordinatorPropertyChanged;
        coordinator.StateChanged += (_, _) => Refresh();
        AttachPage(coordinator.ActivePage);
    }

    // The inverse of IsVisible, for the shell's toolbar / nav pane / Output dock.
    public bool IsNotInFlow => !IsVisible;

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

    // Takes you into the flow where you left off: the Project step if no project is open, a fresh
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

    // Leaves focus mode for the tools (Explorer); "Continue the flow" brings you back.
    [RelayCommand]
    private void ExitFlow() => _navigationService.NavigateTo(typeof(ExplorerViewModel).FullName!);

    private void Refresh()
    {
        IsVisible = _page != null;
        ShowStartFlow = _page is null;
        var inProgress = _coordinator.CurrentStep is > FlowStep.Folder and < FlowStep.Done && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);
        StartFlowLabel = inProgress
            ? $"Continue the flow · {FlowCoordinator.DisplayName(_coordinator.CurrentStep)}"
            : "Start the flow";

        RoundText = RoundTextFor(_coordinator);
        HasRoundText = RoundText.Length > 0;
        if (_page is null)
        {
            return;
        }

        var finished = _coordinator.CurrentStep == FlowStep.Done;
        StepLabel = finished
            ? "Finished"
            : $"Step {(int)_page.FlowStep + 1} of 5 · {FlowCoordinator.DisplayName(_page.FlowStep)}";
        Headline = _page.FlowInstruction ?? FlowGuidance.DefaultInstruction(finished ? FlowStep.Done : _page.FlowStep);
        HelpText = _page.FlowHelp ?? string.Empty;
        HasHelpText = HelpText.Length > 0;
    }

    // "Round 2: fix 2 failed checks" after a loop back, else empty.
    public static string RoundTextFor(IFlowCoordinator coordinator) =>
        coordinator.RunNumber > 1 && coordinator.CurrentStep != FlowStep.Done
            ? $"Round {coordinator.RunNumber}: {coordinator.RoundGoal ?? "build the remaining items"}"
            : string.Empty;
}

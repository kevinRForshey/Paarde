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
// Also owns the single shell's chrome (specs/sdd-workflow R8): IsVisible is true on a flow page,
// where the nav pane is hidden; the Tools menu (OpenTool) leaves for a tools page, and Back to
// <step> returns to the flow from one. ShowRunTools decides the Build/Run toolbar and Output dock.
public sealed partial class FlowGuideViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;
    private readonly INavigationService _navigationService;
    private readonly HowItWorksViewModel? _howItWorks;
    private readonly RunPanelViewModel? _runPanel;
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

    // R9.2: the "Why this step?" expander under the headline.
    [ObservableProperty]
    private string whyText = string.Empty;

    // "← Back to Spec": shown whenever the visible page isn't a flow step (Explorer, Terminal,
    // History, Settings), so the flow is always one click away (R8.3).
    [ObservableProperty]
    private bool showBackToFlow;

    [ObservableProperty]
    private string backToFlowLabel = "← Back to Project";

    // R8.5: the Build/Run toolbar and Output dock show on tools pages and the Test step only.
    [ObservableProperty]
    private bool showRunTools;

    public FlowGuideViewModel(IFlowCoordinator coordinator, INavigationService navigationService, HowItWorksViewModel? howItWorks = null,
        RunPanelViewModel? runPanel = null)
    {
        _coordinator = coordinator;
        _navigationService = navigationService;
        _howItWorks = howItWorks;
        _runPanel = runPanel;
        if (runPanel is not null)
        {
            runPanel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(RunPanelViewModel.HasConfigurations))
                {
                    Refresh();
                }
            };
        }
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

    // The step Back to <step> returns to: the Project step if no project is open, otherwise the
    // step you left (Save, for a finished flow).
    private FlowStep BackTarget =>
        string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath) ? FlowStep.Folder
        : _coordinator.CurrentStep == FlowStep.Done ? FlowStep.Git
        : _coordinator.CurrentStep;

    [RelayCommand]
    private void BackToFlow() => _coordinator.GoTo(BackTarget);

    // R8.2: the rail's Tools menu. pageKey is a page's view model type name (ExplorerViewModel, ...).
    [RelayCommand]
    private void OpenTool(string? pageKey)
    {
        if (!string.IsNullOrWhiteSpace(pageKey))
        {
            _navigationService.NavigateTo(pageKey);
        }
    }

    // Tools ▸ Help: brings the How Paarde works card back and shows it on the Project step.
    [RelayCommand]
    private async Task ShowHelpAsync()
    {
        if (_howItWorks is not null)
        {
            await _howItWorks.ShowAsync();
        }

        _coordinator.GoTo(FlowStep.Folder);
    }

    private void Refresh()
    {
        IsVisible = _page != null;
        ShowBackToFlow = _page is null;
        BackToFlowLabel = $"← Back to {FlowCoordinator.DisplayName(BackTarget)}";
        // specs/ease-of-use R5.2: on the Test step, only once there's something to run; its
        // "add one on the Settings page" message has no place in the flow.
        ShowRunTools = _page is null || (_page.FlowStep == FlowStep.Test && _runPanel?.HasConfigurations != false);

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
        WhyText = FlowGuidance.Why(finished ? FlowStep.Done : _page.FlowStep);
        HasHelpText = HelpText.Length > 0;
    }

    // "Round 2: fix 2 failed checks" after a loop back, else empty.
    public static string RoundTextFor(IFlowCoordinator coordinator) =>
        coordinator.RunNumber > 1 && coordinator.CurrentStep != FlowStep.Done
            ? $"Round {coordinator.RunNumber}: {coordinator.RoundGoal ?? "build the next task"}"
            : string.Empty;
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Planning;

namespace Paarde.Presentation.ViewModels;

// specs/ease-of-use R2: one way to start. The describe card's "How much planning?" choice picks
// what the footer's primary does: draft requirements (Full spec), draft a quick task list (Task
// list) or hand the description to the quick run (Just do it).
public sealed partial class SpecStepViewModel
{
    internal static TimeSpan SuggestDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    private IReadOnlyList<PlanningOptionViewModel>? _planningOptions;
    private CancellationTokenSource? _suggest;
    private PlanningLevel? _lastPick;

    // Set by a click on an option; cleared when the form is. While set, the suggestion only moves
    // the chip, never the selection (design §2).
    private bool _pickedHere;

    public IReadOnlyList<PlanningOptionViewModel> PlanningOptions => _planningOptions ??=
    [
        new(PlanningLevel.FullSpec, "Full spec", "Requirements, design and tasks, each approved. For new features.", PickPlanning),
        new(PlanningLevel.TaskList, "Task list", "Just the steps, approved before building. For small, clear changes.", PickPlanning),
        new(PlanningLevel.JustDoIt, "Just do it", "The agent plans, builds, tests and commits on its own. For tiny fixes.", PickPlanning),
    ];

    [ObservableProperty]
    private PlanningLevel selectedPlanning = PlanningLevel.FullSpec;

    [ObservableProperty]
    private PlanningLevel suggestedPlanning = PlanningLevel.FullSpec;

    // Tests await the debounced suggestion.
    internal Task SuggestionUpdate { get; private set; } = Task.CompletedTask;

    // R2.4: Just do it needs the quick run, and is off when it's blocked (review enforced, no
    // folder, the agent unreachable), with the quick run's own reason.
    private string? JustDoItBlockedReason => QuickRun is null ? "Quick runs aren't available here." : QuickRun.BlockedReason;

    partial void OnSelectedPlanningChanged(PlanningLevel value)
    {
        foreach (var option in PlanningOptions)
        {
            option.IsSelected = option.Level == value;
        }

        UpdatePrimary();
    }

    partial void OnSuggestedPlanningChanged(PlanningLevel value)
    {
        foreach (var option in PlanningOptions)
        {
            option.IsSuggested = option.Level == value;
        }
    }

    partial void OnFeatureDescriptionChanged(string value)
    {
        StartJustDoItCommand.NotifyCanExecuteChanged();
        _suggest?.Cancel();
        _suggest = new CancellationTokenSource();
        SuggestionUpdate = SuggestAfterPauseAsync(_suggest.Token);
    }

    partial void OnShowDescribeChanged(bool value)
    {
        if (value)
        {
            _pickedHere = false;
            RefreshPlanningAvailability();
            _ = LoadLastPickAsync();
        }
    }

    private async Task SuggestAfterPauseAsync(CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(SuggestDelay, cancellation);
            ApplySuggestion();
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke took over.
        }
    }

    private void ApplySuggestion()
    {
        SuggestedPlanning = PlanningSuggester.Suggest(FeatureDescription, JustDoItBlockedReason is null);
        if (_pickedHere)
        {
            return;
        }

        // R2.3: with nothing typed, the project's last pick; once there's text, the suggestion.
        SelectedPlanning = string.IsNullOrWhiteSpace(FeatureDescription) && _lastPick is { } last && IsAvailable(last)
            ? last
            : SuggestedPlanning;
    }

    private bool IsAvailable(PlanningLevel level) => level != PlanningLevel.JustDoIt || JustDoItBlockedReason is null;

    private void PickPlanning(PlanningLevel level)
    {
        if (!IsAvailable(level))
        {
            return;
        }

        _pickedHere = true;
        _lastPick = level;
        SelectedPlanning = level;
        _ = SaveLastPickAsync(level);
    }

    // Called when the quick run's blocked reason may have changed.
    private void RefreshPlanningAvailability()
    {
        var reason = JustDoItBlockedReason;
        PlanningOptions[(int)PlanningLevel.JustDoIt].DisabledReason = reason;
        StartJustDoItCommand.NotifyCanExecuteChanged();
        if (reason is not null && SelectedPlanning == PlanningLevel.JustDoIt)
        {
            _pickedHere = false;
        }

        ApplySuggestion();
    }

    private async Task LoadLastPickAsync()
    {
        try
        {
            var folder = _coordinator.WorkingDirectoryPath;
            var saved = await _settings.ReadSettingAsync<Dictionary<string, string>>(FlowSettingsKeys.LastPlanningByFolder);
            _lastPick = saved is not null && saved.TryGetValue(folder, out var text) && Enum.TryParse<PlanningLevel>(text, out var level) ? level : null;
            ApplySuggestion();
        }
        // Boundary: unreadable settings just mean no remembered pick.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't read the last planning choice.");
        }
    }

    private async Task SaveLastPickAsync(PlanningLevel level)
    {
        try
        {
            var folder = _coordinator.WorkingDirectoryPath;
            var saved = await _settings.ReadSettingAsync<Dictionary<string, string>>(FlowSettingsKeys.LastPlanningByFolder) ?? new();
            saved[folder] = level.ToString();
            await _settings.SaveSettingAsync(FlowSettingsKeys.LastPlanningByFolder, saved);
        }
        // Boundary: failing to remember the pick isn't worth an error on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't save the planning choice.");
        }
    }

    // R2.2: the footer's primary follows the choice.
    private void UpdateDescribePrimary()
    {
        switch (SelectedPlanning)
        {
            case PlanningLevel.TaskList:
                Set("Draft tasks →", DraftSpecCommand, false, keyboardSafe: true);
                break;
            case PlanningLevel.JustDoIt:
                Set("Start quick run →", StartJustDoItCommand, false, keyboardSafe: true);
                break;
            default:
                Set("Draft requirements →", DraftRequirementsCommand, false, keyboardSafe: true);
                break;
        }

        FlowInstruction = HasSpecs ? "Describe the new feature." : "Describe the feature you want to build.";
        FlowHelp = (SelectedPlanning == PlanningLevel.JustDoIt ? JustDoItBlockedReason : null)
            ?? _agentGate?.Reason
            ?? PlanningOptions[(int)SelectedPlanning].Help;
    }

    private bool CanStartJustDoIt() => !IsDrafting && !string.IsNullOrWhiteSpace(FeatureDescription)
        && QuickRun is { IsRunning: false } && JustDoItBlockedReason is null;

    // Design §2: Just do it hands the description to the quick run and starts it; the quick run card
    // then shows the run's progress.
    [RelayCommand(CanExecute = nameof(CanStartJustDoIt))]
    private void StartJustDoIt()
    {
        var quick = QuickRun!;
        quick.Prompt = FeatureDescription.Trim();
        quick.OpenCommand.Execute(null);
        ClearNewSpecForm();
        if (quick.StartCommand.CanExecute(null))
        {
            quick.StartCommand.Execute(null);
        }
    }
}

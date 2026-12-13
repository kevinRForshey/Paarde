using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Paarde.Core.Specs;

namespace Paarde.Presentation.ViewModels;

// specs/quick-run R1.1: the Spec step hosts the Quick run card. While it's open it takes the place
// of the describe card, the spec picker and the workspace, and the flow footer drives the run.
public sealed partial class SpecStepViewModel
{
    // Null in tests that don't need it.
    public QuickRunViewModel? QuickRun { get; }

    public bool HasQuickRun => QuickRun is not null;

    public bool ShowQuickRun => QuickRun?.IsOpen == true;

    // specs/quick-run R7.4: why a quick prompt became a spec, shown above the spec it opened until
    // it's dismissed or the card opens again.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHandoffNote))]
    private string? handoffNote;

    public bool HasHandoffNote => !string.IsNullOrEmpty(HandoffNote);

    [RelayCommand]
    private void DismissHandoffNote() => HandoffNote = null;

    // The hand-off finished when this completes, for tests to await.
    internal Task HandoffCompletion { get; private set; } = Task.CompletedTask;

    private void OnQuickRunHandedOff(QuickRunHandoff handoff) => HandoffCompletion = TakeOverAsync(handoff);

    // R7.2: a long prompt becomes a full spec, drafted from its requirements like "Full spec" would.
    // R7.3: a big plan was saved as an unapproved quick spec; it opens on its Tasks phase for review.
    private async Task TakeOverAsync(QuickRunHandoff handoff)
    {
        try
        {
            QuickRun!.CloseCommand.Execute(null);
            HandoffNote = handoff.Reason;
            if (handoff.TasksPath is { } tasksPath)
            {
                ShowDescribe = false;
                await OpenNewSpecAsync(Path.GetDirectoryName(tasksPath)!);
                if (Workspace is { } ws)
                {
                    ws.SelectedPhase = ws[SpecPhase.Tasks];
                }

                _justDrafted = true;
                UpdatePrimary();
                return;
            }

            SpecName = string.Empty;
            FeatureDescription = handoff.Prompt;
            await DraftRequirementsCommand.ExecuteAsync(null);
        }
        // Boundary: opening the spec reads and writes the spec folder. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Opening the handed-off spec failed.");
            DraftError = $"Couldn't open the new spec: {ex.Message}";
        }
    }

    // Called for every change on the Quick run; its footer label and status line track the run.
    // A finished run wrote a new spec and ticked its tasks, so the constructor also re-reads the
    // spec list when it ends.
    private void OnQuickRunChanged(QuickRunViewModel quick, string? property)
    {
        if (property == nameof(QuickRunViewModel.IsOpen))
        {
            DraftError = string.Empty;
            if (quick.IsOpen)
            {
                HandoffNote = null;
            }

            ShowDescribe = !quick.IsOpen && !HasSpecs;
            foreach (var name in new[] { nameof(ShowQuickRun), nameof(ShowPicker), nameof(ShowWorkspace), nameof(ShowChecklist) })
            {
                OnPropertyChanged(name);
            }
        }

        if (property is nameof(QuickRunViewModel.BlockedReason) or nameof(QuickRunViewModel.Stage))
        {
            RefreshPlanningAvailability();
        }

        UpdatePrimary();
    }
}

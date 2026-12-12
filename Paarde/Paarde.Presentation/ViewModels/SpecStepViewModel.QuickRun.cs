namespace Paarde.Presentation.ViewModels;

// specs/quick-run R1.1: the Spec step hosts the Quick run card. While it's open it takes the place
// of the describe card, the spec picker and the workspace, and the flow footer drives the run.
public sealed partial class SpecStepViewModel
{
    // Null in tests that don't need it.
    public QuickRunViewModel? QuickRun { get; }

    public bool HasQuickRun => QuickRun is not null;

    public bool ShowQuickRun => QuickRun?.IsOpen == true;

    // Called for every change on the Quick run; its footer label and status line track the run.
    // A finished run wrote a new spec and ticked its tasks, so the constructor also re-reads the
    // spec list when it ends.
    private void OnQuickRunChanged(QuickRunViewModel quick, string? property)
    {
        if (property == nameof(QuickRunViewModel.IsOpen))
        {
            DraftError = string.Empty;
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

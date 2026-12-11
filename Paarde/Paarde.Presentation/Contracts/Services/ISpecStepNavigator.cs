using Paarde.Core.Specs;

namespace Paarde.Presentation.Contracts.Services;

// specs/ease-of-use R4.2, R4.3: lets another step send the user to the Spec step on a given phase
// ("Open the design →" from a blocked Build). A go-between, because SpecStepViewModel already
// depends on BuildStepViewModel and the reverse would be a cycle.
public interface ISpecStepNavigator
{
    // Raised after the Spec step is shown, with the phase to select (null: whatever it suggests).
    event EventHandler<SpecPhase?>? PhaseRequested;

    void ShowPhase(SpecPhase? phase);
}

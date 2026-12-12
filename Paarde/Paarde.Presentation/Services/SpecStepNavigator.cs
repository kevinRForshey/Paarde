using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

public sealed class SpecStepNavigator(IFlowCoordinator coordinator) : ISpecStepNavigator
{
    public event EventHandler<SpecPhase?>? PhaseRequested;

    public void ShowPhase(SpecPhase? phase)
    {
        coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back);
        PhaseRequested?.Invoke(this, phase);
    }
}

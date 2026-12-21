using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

public sealed class SpecStepNavigator(IFlowCoordinator coordinator) : ISpecStepNavigator
{
    public event EventHandler<SpecPhase?>? PhaseRequested;

    public event EventHandler<NewSpecRequest>? NewSpecRequested;

    public void ShowPhase(SpecPhase? phase)
    {
        coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back);
        PhaseRequested?.Invoke(this, phase);
    }

    public bool StartNewSpec(string name, string description, bool replace = false)
    {
        coordinator.GoTo(FlowStep.Spec, FlowEntryReason.User);
        var request = new NewSpecRequest(name, description, replace);
        NewSpecRequested?.Invoke(this, request);
        return request.Started;
    }
}

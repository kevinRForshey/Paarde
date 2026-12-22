using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// documents is looked up when used (the documents depend on the flow, which is built after this).
// It brings the step tab forward: when the flow is already on the Spec step, GoTo doesn't navigate,
// so a file tab left in front in Code mode would hide the page (specs/code-mode T26, R8.2, R9.3).
public sealed class SpecStepNavigator(IFlowCoordinator coordinator, Func<IWorkbenchDocuments?>? documents = null) : ISpecStepNavigator
{
    public event EventHandler<SpecPhase?>? PhaseRequested;

    public event EventHandler<NewSpecRequest>? NewSpecRequested;

    public void ShowPhase(SpecPhase? phase)
    {
        coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back);
        documents?.Invoke()?.SelectStep();
        PhaseRequested?.Invoke(this, phase);
    }

    public bool StartNewSpec(string name, string description, bool replace = false)
    {
        coordinator.GoTo(FlowStep.Spec, FlowEntryReason.User);
        documents?.Invoke()?.SelectStep();
        var request = new NewSpecRequest(name, description, replace);
        NewSpecRequested?.Invoke(this, request);
        return request.Started;
    }
}

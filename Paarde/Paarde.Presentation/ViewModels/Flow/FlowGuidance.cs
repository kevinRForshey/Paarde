using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.ViewModels;

namespace Paarde.Presentation.ViewModels.Flow;

// The "what do I do here" sentence for each flow step, when its page doesn't set one.
public static class FlowGuidance
{
    public static string DefaultInstruction(FlowStep step) => step switch
    {
        FlowStep.Folder => "Open a project, or start a new one.",
        FlowStep.Spec => "Choose what to build.",
        FlowStep.Implement => "Let the agent build it.",
        FlowStep.Test => "Check that it works.",
        FlowStep.Git => "Save your work.",
        _ => "All done. Start the next spec when you're ready.",
    };

    // specs/sdd-workflow R3.5: what each phase is for and what "good" looks like, in one sentence.
    public static string PhasePurpose(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => "What the feature must do and why, written so you could test it. No implementation details.",
        SpecPhase.Design => "How it will be built: the parts, the data and the decisions, enough that the tasks follow from it.",
        _ => "Small steps to build it, in order. Each task says which requirements it covers, like _(R1.2)_.",
    };
}

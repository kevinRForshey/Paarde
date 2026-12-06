using Paarde.Core.Flow;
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
}

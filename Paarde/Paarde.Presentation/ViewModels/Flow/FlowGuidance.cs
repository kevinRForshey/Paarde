using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.ViewModels;

namespace Paarde.Presentation.ViewModels.Flow;

// The "what do I do here" text for each flow step, plus the Implement step's sub-stages.
public static class FlowGuidance
{
    public static string DefaultInstruction(FlowStep step) => step switch
    {
        FlowStep.Folder => "Open the folder of the project you want to work on.",
        FlowStep.Spec => "Pick a spec from the list, check the items you want built, and save any edits. Then click Implement.",
        FlowStep.Implement => "Describe what you want built, then click Run agent.",
        FlowStep.Test => "Run the project's checks and confirm the finished items work. Then decide what happens next.",
        FlowStep.Git => "Review the changed files, commit them, and finish the flow.",
        _ => "The flow is complete. Start the next spec when you're ready.",
    };

    // Implement's stages. current: 0 = describe, 1 = run, 2 = review & apply, 3 = all done.
    public static IReadOnlyList<FlowSubStep> ImplementSubSteps(int current)
    {
        string[] titles = ["Describe the work", "Run the agent", "Review & apply changes"];
        return titles
            .Select((title, i) => new FlowSubStep(i + 1, title,
                i < current ? StepState.Done : i == current ? StepState.Current : StepState.Upcoming))
            .ToList();
    }
}

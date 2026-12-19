using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.ViewModels;

namespace Paarde.Presentation.ViewModels.Flow;

// All the flow's explaining text in one place: the "what do I do here" sentence for each step
// (when its page doesn't set one), why each step exists, what each spec phase is for, and the
// How Paarde works card (specs/sdd-workflow R3.5, R9.1, R9.2).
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

    // R9.2: "Why this step?" - the step's place in spec-driven development, two sentences at most.
    public static string Why(FlowStep step) => step switch
    {
        FlowStep.Folder => "Everything the agent reads and changes lives in one project folder. Picking it first keeps the agent's work in one place you can see.",
        FlowStep.Spec => "Writing down what to build before building it is the heart of spec-driven development. Requirements, design and tasks give the agent a plan you've checked, so its work is easy to review.",
        FlowStep.Implement => "The agent builds from the approved tasks, not from a loose chat. Each change it makes traces back to a task and a requirement.",
        FlowStep.Test => "Checks prove the work matches the spec, not just that it looks right. If something fails, the flow loops back to Build with the failures.",
        FlowStep.Git => "Saving commits work you've checked against the spec. One clean commit per spec makes it easy to review or undo later.",
        _ => "The spec is built, checked and saved. Each new spec goes through the same five steps.",
    };

    // R9.1: the How Paarde works card - the five steps, with the three spec phases under Spec.
    public static IReadOnlyList<HowItWorksLine> HowItWorks { get; } =
    [
        new("1", FlowNames.Project, "Open the folder the agent works in.", false),
        new("2", FlowNames.Spec, "Write down what to build, in three phases you approve:", false),
        new("·", "Requirements", "what it must do and why.", true),
        new("·", "Design", "how it will be built.", true),
        new("·", "Tasks", "small steps, each tied to the requirements it covers.", true),
        new("3", FlowNames.Build, "The agent works through the open tasks and ticks them off.", false),
        new("4", FlowNames.Test, "Checks confirm it works. A failure loops back to Build.", false),
        new("5", FlowNames.Save, "Commit the result, then start the next spec.", false),
    ];

    // specs/ease-of-use R8.4: the flow's keyboard shortcuts, listed under How Paarde works.
    public static IReadOnlyList<HowItWorksLine> Shortcuts { get; } =
    [
        new("", "Ctrl+Enter", "Run the big button when it drafts, runs the agent, runs checks or moves on. Applying, approving and saving still need a click.", false),
        new("", "Alt+1 … Alt+5", "Go to Project, Spec, Build, Test or Save.", false),
        new("", "Ctrl+Alt+← / →", "Previous or next step.", false),
        new("", "Ctrl+Shift+P", "Command palette.", false),
        new("", "Ctrl+P", "Open a file by name.", false),
    ];

    // R9.4: the rail's line under Spec. "Design · 2/3" while the earlier phases are open,
    // "Tasks 3/8" (done of total) on the task list; null with no spec open.
    // specs/ease-of-use R4.1, R4.3: why Build is waiting, for the rail. Null when it can run, or
    // when every task is done (then there's nothing to wait for, just nothing left to build).
    public static string? BuildWaitingReason(GateResult? gate) => gate switch
    {
        null => "Choose or start a spec first.",
        { BlockingPhase: null } => null,
        // The gate's own reason names the phase right before Tasks; the rail names the real blocker.
        { BlockingPhase: SpecPhase.Requirements } => SpecGate.ApproveRequirementsFirst,
        { BlockingPhase: SpecPhase.Design } => SpecGate.ApproveDesignFirst,
        _ => gate.BuildBlockedReason,
    };

    public static string? SpecRailText(SpecWorkspaceViewModel? workspace)
    {
        if (workspace is null)
        {
            return null;
        }

        // specs/spec-closed-loop R4.7, R4.9: a closed spec shows its verdict; a reopened one says so.
        if (workspace.Gate.IsClosed)
        {
            return ClosureLabel(workspace.Gate.Closure);
        }

        var progress = SpecProgressText(workspace);
        return workspace.Gate.Closure == SpecClosure.Reopened ? $"Reopened · {progress}" : progress;
    }

    // "Done ✓", "Done with exceptions" or "Reopened"; null for a spec that was never closed.
    public static string? ClosureLabel(SpecClosure closure) => closure switch
    {
        SpecClosure.Done => VerificationMarkdown.VerdictText(SpecVerdict.Done),
        SpecClosure.DoneWithExceptions => VerificationMarkdown.VerdictText(SpecVerdict.DoneWithExceptions),
        SpecClosure.Reopened => "Reopened",
        _ => null,
    };

    private static string SpecProgressText(SpecWorkspaceViewModel workspace)
    {

        var phase = workspace.SelectedPhase;
        if (phase.IsTasks || workspace.Kind == SpecKind.SingleDocument)
        {
            var tasks = workspace[SpecPhase.Tasks];
            return tasks.TaskCount > 0 ? $"Tasks {tasks.DoneTaskCount}/{tasks.TaskCount}" : "Tasks";
        }

        var visible = workspace.VisiblePhases.ToList();
        return $"{phase.Title} · {visible.IndexOf(phase) + 1}/{visible.Count}";
    }

    // specs/sdd-workflow R3.5: what each phase is for and what "good" looks like, in one sentence.
    public static string PhasePurpose(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => "What the feature must do and why, written so you could test it. No implementation details.",
        SpecPhase.Design => "How it will be built: the parts, the data and the decisions, enough that the tasks follow from it.",
        _ => "Small steps to build it, in order. Each task says which requirements it covers, like (R1.2).",
    };
}

public sealed record HowItWorksLine(string Marker, string Title, string Text, bool IsPhase);

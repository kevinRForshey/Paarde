namespace Paarde.Core.Specs;

// specs/sdd-workflow R9.5: the starting documents for "Write it myself". They have the same shape
// the drafting prompts ask the agent for. Guidance sits in HTML comments on their own lines, so
// it's invisible in rendered Markdown and never parsed as a task.
public static class SpecTemplates
{
    public static string For(SpecPhase phase, string specName) => phase switch
    {
        SpecPhase.Requirements => Requirements(specName),
        SpecPhase.Design => Design(specName),
        SpecPhase.Tasks => Tasks(specName),
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    // specs/spec-closed-loop R1.3.5: the sample text a new requirements.md starts with. The quality
    // check flags it when it's still there.
    public const string SampleRequirementTitle = "First requirement";

    public const string SampleRequirementText = "Describe one thing the software must do.";

    public static string Requirements(string specName) => $"""
        # Requirements — {specName}

        ## Context

        <!-- What problem does this solve, and for whom? What exists today? -->

        ## Requirements

        <!-- Number every requirement (R1, R1.1, ...) so tasks can refer to it. One testable statement each. -->

        ### R1 — {SampleRequirementTitle}

        - **R1.1** {SampleRequirementText}

        ## Acceptance criteria

        <!-- How will you know it's done? Number them AC-1, AC-2, ... -->

        ## Non-goals

        <!-- What this change deliberately leaves out. -->

        ## Open questions

        """;

    public static string Design(string specName) => $"""
        # Design — {specName}

        <!-- How the approved requirements will be met. Mention requirement IDs (R1.1) where a part of the design serves them. -->

        ## Approach

        ## Components and changes

        ## Data and interfaces

        ## Error handling

        ## Testing

        ## Risks

        """;

    public static string Tasks(string specName) => $"""
        # Tasks — {specName}

        <!-- One small, testable task per checkbox, written as - [ ] T1 Do something _(R1.1)_ -->
        <!-- End each task with the requirements it covers. Add a test task where it helps. -->

        ## Tasks

        """;
}

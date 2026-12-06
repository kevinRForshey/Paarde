namespace Paarde.Core.Flow;

// R5.5: what the Test page recommends doing after a run's checks and verification.
public enum FlowOutcome
{
    ContinueToGit,
    NextRun,
    FixAndReimplement,
    ReworkSpec,
}

/// <param name="ChecksRun">Whether any check ran this run (false while nothing is configured).</param>
/// <param name="AnyCheckFailed">A check failed, timed out or was cancelled.</param>
/// <param name="OpenItemCount">Spec items still unchecked.</param>
/// <param name="NeedsMoreWorkCount">Items the user marked "needs more work" this run.</param>
/// <param name="SpecProblemFindingCount">Findings the user flagged as a spec problem.</param>
/// <param name="RepeatedNeedsMoreWork">The same item needed more work two runs in a row.</param>
public sealed record OutcomeInputs(
    bool ChecksRun,
    bool AnyCheckFailed,
    int OpenItemCount,
    int NeedsMoreWorkCount = 0,
    int SpecProblemFindingCount = 0,
    bool RepeatedNeedsMoreWork = false);

public sealed record OutcomeRecommendation(FlowOutcome Outcome, string Reason);

public static class FlowOutcomeEvaluator
{
    // Priority: ReworkSpec > FixAndReimplement > NextRun > ContinueToGit (design.md).
    public static OutcomeRecommendation Evaluate(OutcomeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        if (inputs.SpecProblemFindingCount > 0)
        {
            return new(FlowOutcome.ReworkSpec, $"{inputs.SpecProblemFindingCount} finding(s) point at the spec itself.");
        }

        if (inputs.RepeatedNeedsMoreWork)
        {
            return new(FlowOutcome.ReworkSpec, "The same item needed more work two runs in a row, so the spec may be unclear.");
        }

        if (inputs.AnyCheckFailed)
        {
            return new(FlowOutcome.FixAndReimplement, "A check failed. Send the failure back to the agent.");
        }

        if (inputs.NeedsMoreWorkCount > 0)
        {
            return new(FlowOutcome.FixAndReimplement, $"{inputs.NeedsMoreWorkCount} item(s) need more work.");
        }

        if (inputs.OpenItemCount > 0)
        {
            var checks = inputs.ChecksRun ? "Checks pass" : "No checks are configured";
            return new(FlowOutcome.NextRun, $"{checks}, and {inputs.OpenItemCount} spec item(s) are still open.");
        }

        return new(FlowOutcome.ContinueToGit, inputs.ChecksRun
            ? "All checks pass and every spec item is done."
            : "Every spec item is done. No checks are configured.");
    }
}

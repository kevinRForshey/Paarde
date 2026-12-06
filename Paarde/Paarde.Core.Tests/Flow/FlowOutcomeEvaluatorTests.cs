using Paarde.Core.Flow;

namespace Paarde.Core.Tests.Flow;

public class FlowOutcomeEvaluatorTests
{
    [Theory]
    // checksRun, failed, open, needsMore, specProblems, repeated -> outcome
    [InlineData(true, false, 0, 0, 0, false, FlowOutcome.ContinueToGit)]
    [InlineData(false, false, 0, 0, 0, false, FlowOutcome.ContinueToGit)]
    [InlineData(true, false, 3, 0, 0, false, FlowOutcome.NextRun)]
    [InlineData(false, false, 3, 0, 0, false, FlowOutcome.NextRun)]
    [InlineData(true, true, 0, 0, 0, false, FlowOutcome.FixAndReimplement)]
    [InlineData(true, true, 3, 0, 0, false, FlowOutcome.FixAndReimplement)]
    [InlineData(true, false, 3, 1, 0, false, FlowOutcome.FixAndReimplement)]
    [InlineData(true, true, 3, 1, 1, false, FlowOutcome.ReworkSpec)]
    [InlineData(true, false, 0, 0, 1, false, FlowOutcome.ReworkSpec)]
    [InlineData(true, false, 3, 1, 0, true, FlowOutcome.ReworkSpec)]
    public void Evaluate_FollowsPriorityTable(bool checksRun, bool failed, int open, int needsMore, int specProblems, bool repeated, FlowOutcome expected)
    {
        var result = FlowOutcomeEvaluator.Evaluate(new OutcomeInputs(checksRun, failed, open, needsMore, specProblems, repeated));

        Assert.Equal(expected, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }
}

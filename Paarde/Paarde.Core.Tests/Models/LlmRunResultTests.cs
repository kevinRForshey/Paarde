using Paarde.Core.Models;

namespace Paarde.Core.Tests.Models;

public sealed class LlmRunResultTests
{
    [Fact]
    public void CombinedWith_AddsUsage_AndTakesTheRetrysOutcome()
    {
        var first = new LlmRunResult { Success = true, Output = "bad", TotalCostUsd = 0.001, DurationMs = 100, InputTokens = 10, OutputTokens = 5, SessionId = "s1" };
        var retry = new LlmRunResult { Success = false, Output = "good", ErrorMessage = "e", ExitCode = 2, TotalCostUsd = 0.002, DurationMs = 50, InputTokens = 20, OutputTokens = 7, SessionId = "s2" };

        var combined = first.CombinedWith(retry);

        Assert.False(combined.Success);
        Assert.Equal("good", combined.Output);
        Assert.Equal("e", combined.ErrorMessage);
        Assert.Equal(2, combined.ExitCode);
        Assert.Equal(0.003, combined.TotalCostUsd!.Value, 6);
        Assert.Equal(150, combined.DurationMs);
        Assert.Equal(30, combined.InputTokens);
        Assert.Equal(12, combined.OutputTokens);
        Assert.Equal("s2", combined.SessionId);
    }

    [Fact]
    public void CombinedWith_KeepsAOneSidedValue_AndNullWhenNeitherHasOne()
    {
        var first = new LlmRunResult { TotalCostUsd = 0.5, SessionId = "s1" };
        var retry = new LlmRunResult { InputTokens = 4 };

        var combined = first.CombinedWith(retry);

        Assert.Equal(0.5, combined.TotalCostUsd);
        Assert.Equal(4, combined.InputTokens);
        Assert.Null(combined.OutputTokens);
        Assert.Null(combined.DurationMs);
        Assert.Equal("s1", combined.SessionId);
    }
}

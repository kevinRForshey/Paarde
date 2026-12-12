using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Tests.Helpers;

public class UsageFormatterTests
{
    [Fact]
    public void Format_AllParts()
    {
        Assert.Equal("$0.04 · 12.3k in / 1.1k out · 38 s", UsageFormatter.Format(0.0412, 12_345, 1_100, 38_200));
    }

    [Fact]
    public void Format_LeavesOutCostWhenTheRunnerHasNone()
    {
        Assert.Equal("900 in / 20 out · 2 min 5 s", UsageFormatter.Format(null, 900, 20, 125_000));
    }

    [Fact]
    public void Format_NothingReportedIsEmpty()
    {
        Assert.Equal(string.Empty, UsageFormatter.Format(null, null, null, null));
    }

    [Theory]
    [InlineData(0.004, "<$0.01")]
    [InlineData(0.0, "$0")]
    [InlineData(1.5, "$1.50")]
    public void Cost_NeverShowsZeroCents(double usd, string expected)
    {
        Assert.Equal(expected, UsageFormatter.Cost(usd));
    }

    [Theory]
    [InlineData(999, "999")]
    [InlineData(1_000, "1k")]
    [InlineData(2_500_000, "2.5M")]
    public void Tokens_AreCompact(long count, string expected)
    {
        Assert.Equal(expected, UsageFormatter.Tokens(count));
    }
}

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell R2.5: badge text and the words that go with it.
public class ToolWindowBadgesTests
{
    [Theory]
    [InlineData(0, 0, null, null)]
    [InlineData(2, 5, "2", "2 errors")]
    [InlineData(1, 0, "1", "1 error")]
    [InlineData(0, 3, "3", "3 warnings")]
    [InlineData(150, 0, "99+", "150 errors")]
    public void Problems(int errors, int warnings, string? text, string? description) =>
        Assert.Equal((text, description), ToolWindowBadges.ProblemsBadge(errors, warnings));

    [Theory]
    [InlineData(0, null, null)]
    [InlineData(1, "1", "1 changed file")]
    [InlineData(4, "4", "4 changed files")]
    public void Changes(int files, string? text, string? description) =>
        Assert.Equal((text, description), ToolWindowBadges.ChangesBadge(files));

    [Fact]
    public void Run_IsADotWhileRunning()
    {
        Assert.Equal((ToolWindowBadges.RunningDot, "running"), ToolWindowBadges.RunBadge(true));
        Assert.Equal((null, null), ToolWindowBadges.RunBadge(false));
    }
}

using Paarde.Core.Git;

namespace Paarde.Core.Tests.Git;

public class CommitMessageTemplateTests
{
    [Fact]
    public void Build_ListsCompletedItemsAndRuns()
    {
        var message = CommitMessageTemplate.Build("Guided flow", ["T1 Flow step", "T2 Settings"], runCount: 2);

        Assert.Equal("Implement Guided flow\n\nCompleted:\n- T1 Flow step\n- T2 Settings\n\nImplemented over 2 runs.", message.Replace("\r\n", "\n"));
    }

    [Fact]
    public void Build_TruncatesLongSubject()
    {
        var subject = CommitMessageTemplate.Build(new string('a', 100), [], 1);

        Assert.True(subject.Length <= CommitMessageTemplate.SubjectLimit);
        Assert.EndsWith("…", subject);
    }

    [Theory]
    [InlineData("Guided Flow!", "guided-flow")]
    [InlineData("  ---  ", "changes")]
    [InlineData("specs/guided-flow/tasks.md", "specs-guided-flow-tasks-md")]
    public void Slugify(string input, string expected) => Assert.Equal(expected, CommitMessageTemplate.Slugify(input));

    [Fact]
    public void BranchName_ExpandsTokens() =>
        Assert.Equal("flow/guided-flow-20261205-r3",
            CommitMessageTemplate.BranchName("flow/{slug}-{date}-r{run}", "Guided flow", new DateOnly(2026, 12, 5), 3));

    [Fact]
    public void BranchName_DefaultsPattern() =>
        Assert.Equal("spec/guided-flow", CommitMessageTemplate.BranchName(null, "guided-flow", new DateOnly(2026, 1, 1), 1));
}

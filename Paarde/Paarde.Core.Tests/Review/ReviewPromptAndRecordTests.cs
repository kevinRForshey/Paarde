using Paarde.Core.Review;
using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Review;

// specs/enforced-code-review T7, T7a, T21 (Core half).
public class ReviewPromptAndRecordTests
{
    [Fact]
    public void PromptHasInstructionsDiffAndNumberedContent()
    {
        var file = new ReviewInput("src/A.cs", "a\nb\n", "a\nB\n");

        var prompt = Assert.Single(ReviewQuestionPrompt.Build([file]));

        Assert.Contains("\"files\":[", prompt);
        Assert.Contains("## File: src/A.cs", prompt);
        Assert.Contains("+B", prompt);
        Assert.Contains("-b", prompt);
        Assert.Contains("2: B", prompt);
    }

    [Fact]
    public void WholeDocumentHasNoDiff()
    {
        var prompt = ReviewQuestionPrompt.Build([new ReviewInput("specs/x/design.md", "", "# D\n")], wholeDocument: true)[0];

        Assert.Contains("(whole document)", prompt);
        Assert.DoesNotContain("### Diff", prompt);
    }

    // specs/clean-flow-ui T13 (R4.6, R4.7).
    [Fact]
    public void EachFileHeadingSaysHowManyQuestionsToWrite()
    {
        var code = new ReviewInput("src/A.cs", "a\n", "b\n");
        var spec = new ReviewInput("specs/x/requirements.md", "", "# R\n");

        var prompt = Assert.Single(ReviewQuestionPrompt.Build([code, spec],
            questionsFor: f => f == spec ? ReviewQuestionCounts.SpecDocument : ReviewQuestionCounts.CodeFile));

        Assert.Contains("## File: src/A.cs — 3 questions", prompt);
        Assert.Contains("## File: specs/x/requirements.md — 6 questions", prompt);
        Assert.Contains("as many multiple-choice questions as its \"## File\" heading asks for", prompt);
        Assert.Contains("## File: src/A.cs — 3 questions", Assert.Single(ReviewQuestionPrompt.Build([code])));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(6, 3)]
    public void QuizLength_IsThreeOrWhatAShortDocumentAllows(int available, int length) =>
        Assert.Equal(length, QuizPlan.Length(available));

    [Fact]
    public void BatchesStayUnderTheCap()
    {
        var body = string.Join("\n", Enumerable.Range(0, 400).Select(i => $"line number {i} with some padding text"));
        var files = Enumerable.Range(0, 6).Select(i => new ReviewInput($"f{i}.cs", "", body)).ToList();

        var batches = ReviewQuestionPrompt.Build(files);

        Assert.True(batches.Count > 1);
        Assert.All(batches, b => Assert.True(b.Length <= ReviewQuestionPrompt.MaxPromptChars));
        Assert.Equal(6, batches.Sum(b => b.Split("## File: ").Length - 1));
    }

    [Fact]
    public void HugeFileIsCutToItsChanges()
    {
        var lines = Enumerable.Range(0, 1900).Select(i => $"unchanged line {i} with padding padding padding padding padding").ToList();
        var original = string.Join("\n", lines);
        lines[1500] = "the one changed line";

        var prompt = Assert.Single(ReviewQuestionPrompt.Build([new ReviewInput("big.cs", original, string.Join("\n", lines))]));

        Assert.Contains("around the changes", prompt);
        Assert.Contains("1501: the one changed line", prompt);
        Assert.DoesNotContain("\n10: unchanged", prompt);
        Assert.Contains("…", prompt);
    }

    [Fact]
    public void RewrittenHugeFileCapsTheDiff()
    {
        var original = string.Join("\n", Enumerable.Range(0, 3000).Select(i => $"old line {i} with padding padding padding"));
        var selected = string.Join("\n", Enumerable.Range(0, 3000).Select(i => $"new line {i} with padding padding padding"));

        var prompt = Assert.Single(ReviewQuestionPrompt.Build([new ReviewInput("big.cs", original, selected)]));

        Assert.True(prompt.Length <= ReviewQuestionPrompt.MaxPromptChars);
        Assert.Contains("more changed lines", prompt);
        Assert.Contains("around the changes", prompt);
    }

    [Fact]
    public void RequirementIndexKeepsText()
    {
        var index = RequirementIndex.Parse("### R1 — Settings\n- **R1.1** The page _offers_ modes.\n- **R1.2**\n");

        Assert.Equal("Settings", index.TextOf("R1"));
        Assert.Equal("The page _offers_ modes.", index.TextOf("r1.1"));
        Assert.Equal(string.Empty, index.TextOf("R1.2"));
        Assert.Equal(string.Empty, index.TextOf("R9"));
    }

    [Fact]
    public void RecordSummaryAndTrailer()
    {
        var record = new ReviewRecord(ReviewMode.SuperStrict, true, true,
        [
            new("specs/x/design.md", ReviewItemKind.SpecCheck, true, false, 1, 2, QuestionSource.Llm),
            new("a.cs", ReviewItemKind.CodeFile, true, false, 1, 0, QuestionSource.Local),
            new("b.cs", ReviewItemKind.CodeFile, false, true, 0, 0, null),
        ]);

        Assert.Equal("Reviewed 1/2 · Super strict (project) · large change · 2 retries", record.Summary());
        Assert.Equal("Paarde-Review: superStrict, 1 file reviewed, 2 questions", record.CommitTrailer());
        Assert.Equal("Reviewed 0/0 · Required", new ReviewRecord(ReviewMode.Required, false, false, []).Summary());
    }
}

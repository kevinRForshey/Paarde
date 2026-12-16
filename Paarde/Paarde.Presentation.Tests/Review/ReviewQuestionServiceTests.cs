using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Review;

public class ReviewQuestionServiceTests
{
    private readonly FakeLlmRunner _llm = new();

    private ReviewQuestionService CreateSut() => new(_llm, new Random(7));

    private static ReviewQuestionRequest Request(string path, string before, string after, IReadOnlyList<ReviewInput>? set = null)
    {
        var input = new ReviewInput(path, before, after);
        return new ReviewQuestionRequest(input, null, false, set ?? [input]);
    }

    private static string Lines(string prefix, int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(i => $"var {prefix}Value{i} = Compute{prefix}({i});"));

    [Fact]
    public async Task ValidAnswer_GivesLlmQuestions_WithoutResumingASession()
    {
        _llm.ResultToReturn = new LlmRunResult { Success = true, Output = ReviewTestData.QuestionJson("src/a.cs") };
        var request = Request("src/a.cs", "", "line one\nline two");

        var result = await CreateSut().GenerateAsync([request], "/repo");

        var pool = result[request];
        Assert.False(pool.UsedFallback);
        Assert.Equal(2, pool.Questions.Count);
        Assert.All(pool.Questions, q => Assert.Equal(QuestionSource.Llm, q.Source));
        Assert.Null(_llm.LastResumeSessionId);
        Assert.Equal("/repo", _llm.LastWorkingDirectory);
    }

    [Fact]
    public async Task SecondCall_ForTheSameContent_UsesTheCache()
    {
        _llm.ResultToReturn = new LlmRunResult { Success = true, Output = ReviewTestData.QuestionJson("a.cs") };
        var sut = CreateSut();

        await sut.GenerateAsync([Request("a.cs", "", "x")], "/repo");
        await sut.GenerateAsync([Request("a.cs", "", "x")], "/repo");
        await sut.GenerateAsync([Request("a.cs", "", "x")], "/repo", refresh: true);

        Assert.Equal(2, _llm.CallCount);
        Assert.Equal(2, sut.RunCount);
    }

    [Fact]
    public async Task FailedRun_FallsBackToLocalQuestions()
    {
        _llm.ResultToReturn = new LlmRunResult { Success = false, ErrorMessage = "offline" };
        var request = Request("a.cs", Lines("Old", 6), Lines("New", 6));

        var pool = (await CreateSut().GenerateAsync([request], "/repo"))[request];

        Assert.True(pool.UsedFallback);
        Assert.NotEmpty(pool.Questions);
        Assert.All(pool.Questions, q => Assert.Equal(QuestionSource.Local, q.Source));
        Assert.Contains("offline", pool.Problem);
    }

    [Fact]
    public async Task ThrowingRunner_FallsBack_InsteadOfThrowing()
    {
        _llm.ExceptionToThrow = new InvalidOperationException("boom");
        var request = Request("a.cs", Lines("Old", 6), Lines("New", 6));

        var pool = (await CreateSut().GenerateAsync([request], "/repo"))[request];

        Assert.True(pool.UsedFallback);
        Assert.Contains("boom", pool.Problem);
    }

    [Fact]
    public async Task NothingToAskAbout_IsBlocked()
    {
        _llm.ResultToReturn = new LlmRunResult { Success = true, Output = "no json here" };
        var request = Request("a.cs", "", "x");

        var pool = (await CreateSut().GenerateAsync([request], "/repo"))[request];

        Assert.True(pool.IsBlocked);
        Assert.NotNull(pool.Problem);
    }

    [Fact]
    public async Task InvalidQuestions_AreDropped()
    {
        _llm.ResultToReturn = new LlmRunResult
        {
            Success = true,
            Output = """{"files":[{"path":"a.cs","questions":[{"text":"Q","options":["a","a","b","c"],"correct":0,"explanation":"e","lines":[1,1]}]}]}""",
        };
        var request = Request("a.cs", "", "x");

        var pool = (await CreateSut().GenerateAsync([request], "/repo"))[request];

        Assert.True(pool.IsBlocked);
    }
}

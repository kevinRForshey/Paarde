using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Review;

public class ReviewQuestionViewModelTests
{
    private readonly List<bool> _loads = [];

    private static ReviewQuestion Question(string text, QuestionSource source = QuestionSource.Llm) =>
        new("a.cs", text, ["Right", "W1", "W2", "W3"], 0, "Because.", 1, 1, source);

    private ReviewQuestionViewModel CreateSut(params QuestionPool[] pools)
    {
        var queue = new Queue<QuestionPool>(pools);
        return new ReviewQuestionViewModel(refresh =>
        {
            _loads.Add(refresh);
            return Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }, new Random(3));
    }

    private static int CorrectOption(ReviewQuestionViewModel sut) => sut.Options.Single(o => o.Text == "Right").Index;

    [Fact]
    public async Task CorrectAnswer_Passes()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1")], false, null));
        await sut.LoadAsync();
        var passed = false;
        sut.Passed += (_, _) => passed = true;

        Assert.False(sut.SubmitCommand.CanExecute(null));
        sut.Choose(CorrectOption(sut));
        await sut.SubmitCommand.ExecuteAsync(null);

        Assert.True(sut.IsPassed);
        Assert.True(passed);
        Assert.True(sut.LastAnswerCorrect);
        Assert.Equal(QuestionSource.Llm, sut.PassedWith);
        Assert.Equal(1, sut.QuestionsAnswered);
        Assert.False(sut.SubmitCommand.CanExecute(null));
    }

    [Fact]
    public async Task WrongAnswer_ShowsTheAnswer_AndAsksADifferentQuestion()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1"), Question("Q2")], false, null));
        await sut.LoadAsync();
        var first = sut.Current!.Text;

        sut.Choose((CorrectOption(sut) + 1) % 4);
        await sut.SubmitCommand.ExecuteAsync(null);

        Assert.False(sut.IsPassed);
        Assert.False(sut.LastAnswerCorrect);
        Assert.Contains("Right", sut.Feedback);
        Assert.NotEqual(first, sut.Current!.Text);
        Assert.Equal(-1, sut.SelectedIndex);
        Assert.Equal(1, sut.WrongAnswers);
    }

    [Fact]
    public async Task UsedUpPool_AsksForANewOne()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1")], false, null), new QuestionPool([Question("Q9")], false, null));
        await sut.LoadAsync();

        sut.Choose((CorrectOption(sut) + 1) % 4);
        await sut.SubmitCommand.ExecuteAsync(null);

        Assert.Equal([false, true], _loads);
        Assert.Equal("Q9", sut.Current!.Text);
    }

    [Fact]
    public async Task LocalPool_ShowsTheNote_AndOffersTryAgain()
    {
        var sut = CreateSut(new QuestionPool([Question("L1", QuestionSource.Local)], true, "offline"), new QuestionPool([Question("Q1")], false, null));
        await sut.LoadAsync();

        Assert.True(sut.IsLocal);
        Assert.True(sut.TryAgainCommand.CanExecute(null));

        await sut.TryAgainCommand.ExecuteAsync(null);

        Assert.False(sut.IsLocal);
        Assert.False(sut.TryAgainCommand.CanExecute(null));
    }

    [Fact]
    public async Task EmptyPool_IsBlocked()
    {
        var sut = CreateSut(new QuestionPool([], true, "nothing"));
        await sut.LoadAsync();

        Assert.True(sut.IsBlocked);
        Assert.Null(sut.Current);
        Assert.Equal("nothing", sut.Problem);
        Assert.True(sut.TryAgainCommand.CanExecute(null));
    }

    [Fact]
    public async Task Reset_ClearsAPass()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1")], false, null));
        await sut.LoadAsync();
        sut.Choose(CorrectOption(sut));
        await sut.SubmitCommand.ExecuteAsync(null);

        await sut.ResetAsync();

        Assert.False(sut.IsPassed);
        Assert.Null(sut.PassedWith);
        Assert.False(sut.HasFeedback);
    }

    [Fact]
    public async Task ShowLines_RaisesTheQuestion()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1")], false, null));
        await sut.LoadAsync();
        ReviewQuestion? shown = null;
        sut.ShowLinesRequested += (_, q) => shown = q;

        sut.ShowLinesCommand.Execute(null);

        Assert.Equal("Q1", shown?.Text);
    }

    [Fact]
    public async Task Choose_SelectsOneOption()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1")], false, null));
        await sut.LoadAsync();

        sut.Choose(2);
        sut.Choose(9);

        Assert.Equal(2, sut.SelectedIndex);
        Assert.Equal([false, false, true, false], sut.Options.Select(o => o.IsSelected));
        Assert.Equal("3", sut.Options[2].Key);
    }

    // specs/clean-flow-ui T14: rows that don't advance manually still draw right after a wrong answer.
    [Fact]
    public async Task SingleQuestionRow_IsNotLeftWaitingForNext()
    {
        var sut = CreateSut(new QuestionPool([Question("Q1"), Question("Q2")], false, null));
        await sut.LoadAsync();

        sut.Choose((CorrectOption(sut) + 1) % 4);
        await sut.SubmitCommand.ExecuteAsync(null);

        Assert.False(sut.IsAwaitingNext);
        sut.Choose(CorrectOption(sut));
        Assert.True(sut.SubmitCommand.CanExecute(null));
        Assert.Equal(2, sut.PoolSize);
    }
}

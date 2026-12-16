using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Review;

// specs/clean-flow-ui T14, T15 (R4.3–R4.8, R4.13).
public class ReviewQuizViewModelTests
{
    private readonly List<bool> _loads = [];

    private static ReviewQuestion Question(string text, QuestionSource source = QuestionSource.Llm) =>
        new("specs/x/requirements.md", text, ["Right", "W1", "W2", "W3"], 0, "Because.", 1, 2, source);

    private static QuestionPool Pool(int count, string prefix = "Q") =>
        new([.. Enumerable.Range(1, count).Select(i => Question($"{prefix}{i}"))], false, null);

    private ReviewQuizViewModel CreateSut(params QuestionPool[] pools)
    {
        var queue = new Queue<QuestionPool>(pools);
        return new ReviewQuizViewModel(refresh =>
        {
            _loads.Add(refresh);
            return Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }, new Random(5));
    }

    private static async Task Answer(ReviewQuizViewModel sut, bool correctly)
    {
        var right = sut.Question.Options.Single(o => o.Text == "Right").Index;
        sut.Question.Choose(correctly ? right : (right + 1) % 4);
        await sut.Question.SubmitCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task ThreeCorrectAnswers_PassTheQuiz()
    {
        var sut = CreateSut(Pool(6));
        var passed = 0;
        sut.Passed += (_, _) => passed++;
        await sut.LoadAsync();

        Assert.Equal(3, sut.Length);
        Assert.Equal("Question 1 of 3", sut.ProgressText);
        Assert.Equal([QuizDotState.Current, QuizDotState.ToGo, QuizDotState.ToGo], sut.Dots.Select(d => d.State));
        Assert.False(sut.IsShortDocument);
        Assert.False(sut.NextCommand.CanExecute(null));

        var asked = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            asked.Add(sut.Question.Current!.Text);
            await Answer(sut, correctly: true);
            if (i < 2)
            {
                Assert.True(sut.NextCommand.CanExecute(null));
                Assert.Equal(0, passed);
                await sut.NextCommand.ExecuteAsync(null);
                Assert.Equal($"Question {i + 2} of 3", sut.ProgressText);
            }
        }

        Assert.True(sut.IsPassed);
        Assert.Equal(1, passed);
        Assert.Equal("Quiz passed", sut.ProgressText);
        Assert.All(sut.Dots, d => Assert.True(d.IsDone));
        Assert.Equal(3, asked.Distinct().Count());
        Assert.False(sut.NextCommand.CanExecute(null));
        Assert.Equal(3, sut.QuestionsAnswered);
        Assert.Equal(0, sut.WrongAnswers);
    }

    [Fact]
    public async Task WrongAnswer_KeepsTheCount_AndNextBringsAnUnaskedQuestion()
    {
        var sut = CreateSut(Pool(6));
        await sut.LoadAsync();
        var first = sut.Question.Current!.Text;
        await Answer(sut, correctly: true);
        await sut.NextCommand.ExecuteAsync(null);
        var second = sut.Question.Current!.Text;

        await Answer(sut, correctly: false);

        // R4.5: the wrong question stays on screen (Show in document) until Next.
        Assert.Equal(second, sut.Question.Current!.Text);
        Assert.True(sut.Question.HasLines);
        Assert.Contains("Right", sut.Question.Feedback);
        Assert.False(sut.Question.SubmitCommand.CanExecute(null));
        var chosen = sut.Question.SelectedIndex;
        sut.Question.Choose((chosen + 1) % 4);
        Assert.Equal(chosen, sut.Question.SelectedIndex);
        Assert.Equal(1, sut.CorrectCount);
        Assert.Equal("Question 2 of 3", sut.ProgressText);

        await sut.NextCommand.ExecuteAsync(null);

        Assert.NotEqual(first, sut.Question.Current!.Text);
        Assert.NotEqual(second, sut.Question.Current!.Text);
        Assert.Equal(string.Empty, sut.Question.Feedback);
        Assert.Equal("Question 2 of 3", sut.ProgressText);
        Assert.Equal(2, sut.QuestionsAnswered);
        Assert.Equal(1, sut.WrongAnswers);
    }

    [Fact]
    public async Task UsedUpPool_IsRefreshedOnce()
    {
        var sut = CreateSut(Pool(3), Pool(6, "R"));
        await sut.LoadAsync();

        for (var i = 0; i < 3; i++)
        {
            await Answer(sut, correctly: false);
            await sut.NextCommand.ExecuteAsync(null);
        }

        Assert.Equal([false, true], _loads);
        Assert.StartsWith("R", sut.Question.Current!.Text);
        Assert.Equal(3, sut.Length);
        Assert.Equal(3, sut.WrongAnswers);
    }

    [Theory]
    [InlineData(2, "This document is short, so the quiz has 2 questions.")]
    [InlineData(1, "This document is short, so the quiz has 1 question.")]
    public async Task ShortPool_ShortensTheQuiz(int available, string note)
    {
        var sut = CreateSut(Pool(available));
        await sut.LoadAsync();

        Assert.Equal(available, sut.Length);
        Assert.True(sut.IsShortDocument);
        Assert.Equal(note, sut.ShortDocumentNote);
        Assert.Equal(available, sut.Dots.Count);

        for (var i = 0; i < available; i++)
        {
            await Answer(sut, correctly: true);
            if (i < available - 1)
            {
                await sut.NextCommand.ExecuteAsync(null);
            }
        }

        Assert.True(sut.IsPassed);
    }

    [Fact]
    public async Task EmptyPool_BlocksTheQuiz()
    {
        var sut = CreateSut(new QuestionPool([], true, "Too short."));
        await sut.LoadAsync();

        Assert.True(sut.IsBlocked);
        Assert.Equal(0, sut.Length);
        Assert.False(sut.IsShortDocument);
        Assert.Empty(sut.Dots);
        Assert.Equal("Too short.", sut.Question.Problem);
    }

    [Fact]
    public async Task Reset_StartsOver_AndKeepsTheRecordCounts()
    {
        var sut = CreateSut(Pool(6));
        await sut.LoadAsync();
        await Answer(sut, correctly: true);
        await sut.NextCommand.ExecuteAsync(null);
        await Answer(sut, correctly: false);

        await sut.ResetAsync();

        Assert.Equal(0, sut.CorrectCount);
        Assert.False(sut.IsPassed);
        Assert.Equal("Question 1 of 3", sut.ProgressText);
        Assert.Equal(QuizDotState.Current, sut.Dots[0].State);
        Assert.True(sut.Question.SubmitCommand.CanExecute(null) is false);
        Assert.False(sut.Question.IsAwaitingNext);
        Assert.Equal(2, sut.QuestionsAnswered);
        Assert.Equal(1, sut.WrongAnswers);
    }

    [Fact]
    public async Task Enter_SubmitsThenGoesNext()
    {
        var sut = CreateSut(Pool(6));
        await sut.LoadAsync();
        var first = sut.Question.Current!.Text;
        sut.Question.Choose(sut.Question.Options.Single(o => o.Text == "Right").Index);

        await sut.PrimaryActionAsync();
        Assert.Equal(1, sut.CorrectCount);

        await sut.PrimaryActionAsync();
        Assert.NotEqual(first, sut.Question.Current!.Text);
        Assert.Null(sut.Question.LastAnswerCorrect);
    }
}

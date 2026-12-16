using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Review;

public sealed class CodeReviewViewModelTests : IDisposable
{
    private readonly FakeLlmRunner _questionLlm = new();
    private readonly FakePromptResultStore _results = new();
    private readonly FakeApplyOrchestrationService _apply = new();
    private readonly FakeDialogService _dialog = new() { ConfirmResultToReturn = true };
    private readonly FakeReviewPolicyProvider _policy = new();
    private readonly FakeRunSessionStore _sessions = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeReview_").FullName;
    private TutorialViewModel? _tutorial;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CodeReviewViewModel CreateSut(params (string Path, string Before, string After)[] files)
    {
        _tutorial = new TutorialViewModel(_results, _apply, new FakeApplyHistoryLog(), _dialog, new FakeLlmRunner(), new PromptTemplateProvider(), new FakeFileSavePickerService(), new FakeLocalSettingsService(), new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        var sut = new CodeReviewViewModel(_tutorial, _policy, new ReviewQuestionService(_questionLlm, new Random(5)), _results, _sessions, _dispatcher, new Random(5));
        _results.SetResult("tutorial", files.Select(f => new ProposedFileChangeViewModel(f.Path, f.After, f.Before)).ToList(), _root);
        sut.CanApplyAll();
        return sut;
    }

    private TutorialViewModel Tutorial => _tutorial!;

    private static (string, string, string) Code(string path) => (path, "old line\n", "new line\n");

    private static async Task PassAsync(ReviewQuestionViewModel question)
    {
        question.Choose(question.Options.Single(o => o.Text == "Right").Index);
        await question.SubmitCommand.ExecuteAsync(null);
    }

    // specs/clean-flow-ui R4.12: every question of a spec document's quiz, answered correctly.
    private static async Task PassAsync(ReviewQuizViewModel quiz)
    {
        while (!quiz.IsPassed)
        {
            if (quiz.NextCommand.CanExecute(null))
            {
                await quiz.NextCommand.ExecuteAsync(null);
            }

            await PassAsync(quiz.Question);
        }
    }

    [Fact]
    public void Off_HasNoRows_AndNeverAsksForQuestions()
    {
        var sut = CreateSut(Code("a.cs"));

        Assert.False(sut.IsEnforced);
        Assert.Empty(sut.Items);
        Assert.True(sut.CanApplyAll());
        Assert.True(Tutorial.ApplySelectedCommand.CanExecute(null));
        Assert.Equal(0, _questionLlm.CallCount);
    }

    [Fact]
    public async Task Required_BlocksApply_UntilEveryFileIsTicked()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"), Code("b.cs"));

        Assert.Equal(2, sut.Items.Count);
        Assert.False(Tutorial.ApplySelectedCommand.CanExecute(null));
        Assert.Equal("Review 2 more files to apply.", sut.BlockingReason);
        Assert.Equal("0 of 2 files reviewed", sut.ProgressText);

        // R5.8: invoking the command directly still doesn't write.
        await Tutorial.ApplySelectedCommand.ExecuteAsync(null);
        Assert.Equal(0, _apply.PreviewCallCount);
        Assert.Equal(sut.BlockingReason, Tutorial.ApplyStatusMessage);

        sut.Items[0].IsReviewed = true;
        Assert.True(sut.CanApplyFile("a.cs"));
        Assert.False(sut.CanApplyFile("b.cs"));

        sut.Items[1].IsReviewed = true;
        Assert.True(sut.IsOpen);
        Assert.Null(sut.BlockingReason);
        Assert.True(Tutorial.ApplySelectedCommand.CanExecute(null));
        Assert.Equal(0, _questionLlm.CallCount);
    }

    [Fact]
    public void Editing_AReviewedFile_ClearsItsTick()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"));
        sut.Items[0].IsReviewed = true;

        Tutorial.Files[0].EditedContent = "something else\n";

        Assert.False(sut.CanApplyAll());
        Assert.True(sut.Items[0].ChangedSinceReview);
        Assert.Equal("Changed since review", sut.Items[0].StatusText);
    }

    [Fact]
    public async Task SuperStrict_NeedsTheQuestion_BeforeTheTick()
    {
        _questionLlm.ResultToReturn = new LlmRunResult { Success = true, Output = ReviewTestData.QuestionJson("a.cs") };
        _policy.Set(ReviewMode.SuperStrict);
        var sut = CreateSut(Code("a.cs"));
        var row = sut.Items[0];

        row.IsReviewed = true;
        Assert.False(row.IsReviewed);
        Assert.NotNull(row.CanTickReason);

        await PassAsync(row.Question!);
        row.IsReviewed = true;

        Assert.True(row.IsDone);
        Assert.True(sut.CanApplyAll());
        Assert.Equal(1, _questionLlm.CallCount);
    }

    [Fact]
    public async Task LargeChange_WithASpec_AsksAboutTheSpec_AndMakesCodeOptional()
    {
        var spec = Path.Combine(_root, "specs", "demo");
        Directory.CreateDirectory(spec);
        File.WriteAllText(Path.Combine(spec, "requirements.md"), "# Requirements\n\n- R1 Do things.\n");
        _questionLlm.ResultToReturn = new LlmRunResult { Success = true, Output = ReviewTestData.QuestionJson("specs/demo/requirements.md") };
        _policy.Set(ReviewMode.SuperStrict, largeFiles: 1);
        var sut = CreateSut(Code("a.cs"), Code("b.cs"));

        sut.SetActiveSpec(SpecFolder.ForFolder(spec));

        Assert.Equal(3, sut.Items.Count);
        var check = sut.Items[0];
        Assert.True(check.IsSpecCheck);
        Assert.All(sut.Items.Skip(1), i => Assert.True(i.IsOptional));
        Assert.Equal("Pass 1 spec quiz to apply.", sut.BlockingReason);
        Assert.False(sut.CanApplyFile("a.cs"));
        Assert.NotNull(sut.LargeChangeNote);

        // specs/clean-flow-ui R4.12: the spec document asks a quiz (2 long with this test data).
        var quiz = Assert.IsType<ReviewQuizViewModel>(check.Quiz);
        Assert.True(check.HasQuiz);
        Assert.False(check.HasSingleQuestion);
        Assert.Same(quiz.Question, check.Question);
        Assert.Equal(2, quiz.Length);
        await PassAsync(quiz.Question);
        Assert.False(sut.CanApplyAll());

        await PassAsync(quiz);

        Assert.True(sut.CanApplyAll());
        var record = check.ToRecord();
        Assert.Equal(2, record.QuizLength);
        Assert.Equal(2, record.QuestionsAnswered);
        Assert.Null(sut.Items[1].Quiz);
        Assert.Null(sut.Items[1].ToRecord().QuizLength);
    }

    [Fact]
    public void LargeChange_WithoutASpec_StillNeedsEveryFile()
    {
        _policy.Set(ReviewMode.Required, largeFiles: 1);
        var sut = CreateSut(Code("a.cs"), Code("b.cs"));

        Assert.True(sut.Plan.LargeWithoutSpec);
        Assert.Contains("no spec", sut.LargeChangeNote);
        Assert.Equal(2, sut.Gate.FilesRemaining);
    }

    [Fact]
    public void TurningReviewOn_AfterTheRun_Replans()
    {
        var sut = CreateSut(Code("a.cs"));

        _policy.Set(ReviewMode.Required);

        Assert.Single(sut.Items);
        Assert.False(Tutorial.ApplySelectedCommand.CanExecute(null));
    }

    [Fact]
    public void NewRun_StartsTheReviewAgain()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"));
        sut.Items[0].IsReviewed = true;

        _results.SetResult("again", [new ProposedFileChangeViewModel("a.cs", "new line\n", "old line\n")], _root);

        Assert.False(sut.CanApplyAll());
    }

    [Fact]
    public void NextUnreviewed_SkipsDoneRows()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"), Code("b.cs"), Code("c.cs"));
        sut.SelectedItem = sut.Items[0];
        sut.Items[1].IsReviewed = true;

        sut.NextUnreviewedCommand.Execute(null);

        Assert.Same(sut.Items[2], sut.SelectedItem);
    }

    [Fact]
    public void StepApply_IsGatedPerFile()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"));
        var file = Tutorial.Files[0];
        var hunk = new ProposedHunk("Step", "Why", "new line", null);
        var step = new TutorialStepViewModel(hunk, file, _root, null, new FakeFileChangeApplyService(), new FakeLlmRunner(), Tutorial, 1, 1);

        Assert.False(step.ApplyCommand.CanExecute(null));
        step.ApplyCommand.Execute(null);
        Assert.Equal(sut.BlockingReason, step.StatusMessage);

        sut.Items[0].IsReviewed = true;

        Assert.True(step.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_AttachesTheReviewRecord()
    {
        _policy.Set(ReviewMode.Required);
        var sut = CreateSut(Code("a.cs"));
        sut.Items[0].IsReviewed = true;
        _apply.PreviewToReturn = new ApplyPreview(1, 1);
        _apply.ApplySelectedResultToReturn = new ApplyBatchResult([new FileApplyResult("a.cs", FileApplyOutcome.Applied)]);

        await Tutorial.ApplySelectedCommand.ExecuteAsync(null);

        var record = Assert.Single(_sessions.AttachedReviews);
        Assert.Equal(ReviewMode.Required, record.Mode);
        Assert.Equal(1, record.FilesReviewed);
    }
}

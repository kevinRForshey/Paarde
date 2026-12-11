using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Review;

// specs/enforced-code-review T18: Approve asks a question first when review is enforced (AC-5, R4.2, R4.3).
public class SpecApprovalCheckTests : IDisposable
{
    private const string Requirements = "# R\n### R1 — List\n- **R1.1** Show.\n- **R1.2** Add.\n";

    private readonly string _root = Directory.CreateTempSubdirectory("PaardeApprovalCheck_").FullName;
    private readonly FakeReviewPolicyProvider _policy = new();
    private readonly FakeLlmRunner _llm = new();
    private readonly SpecApprovalChecks _checks;

    public SpecApprovalCheckTests()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "requirements.md"), Requirements);
        _policy.Set(ReviewMode.Required, largeFiles: 20);
        _llm.ResultToReturn = new LlmRunResult { Success = true, Output = ReviewTestData.QuestionJson("specs/demo/requirements.md") };
        _checks = new SpecApprovalChecks(_policy, new ReviewQuestionService(_llm, new Random(3)), new Random(3));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder => Path.Combine(_root, "specs", "demo");

    private SpecWorkspaceViewModel Open(SpecApprovalChecks? checks) =>
        new(SpecFolder.ForFolder(Folder), new FakeDialogService(), new FakeUiDispatcher()) { ApprovalChecks = checks, ProjectFolder = _root };

    private static void Answer(SpecApprovalCheckViewModel check, bool correctly)
    {
        var question = check.Quiz.Question;
        var right = question.Current!.CorrectIndex;
        question.Choose(correctly ? right : (right + 1) % 4);
        question.SubmitCommand.Execute(null);
    }

    // specs/clean-flow-ui R4.4: every question of the quiz, answered correctly.
    private static void PassQuiz(SpecApprovalCheckViewModel check)
    {
        while (!check.IsPassed)
        {
            if (check.Quiz.NextCommand.CanExecute(null))
            {
                check.Quiz.NextCommand.Execute(null);
            }

            Answer(check, correctly: true);
        }
    }

    [Fact]
    public async Task Required_ApproveAsksFirst_AndAWrongAnswerKeepsItUnapproved()
    {
        using var ws = Open(_checks);
        var req = ws[SpecPhase.Requirements];

        Assert.False(await ws.ApproveAsync(SpecPhase.Requirements));

        var check = Assert.IsType<SpecApprovalCheckViewModel>(req.ApprovalCheck);
        Assert.Equal("specs/demo/requirements.md", check.RelativePath);
        Assert.Equal("Quiz: requirements.md", check.Heading);
        Assert.False(req.ShowApprove);
        Assert.NotNull(check.Quiz.Question.Current);

        Answer(check, correctly: false);

        Assert.Equal(PhaseStatus.Draft, req.Status);
        Assert.False(check.IsPassed);
    }

    [Fact]
    public async Task PassedQuiz_BringsBackApprove_AndTheSameContentIsntAskedAgain()
    {
        using var ws = Open(_checks);
        var req = ws[SpecPhase.Requirements];
        await ws.ApproveAsync(SpecPhase.Requirements);

        PassQuiz(req.ApprovalCheck!);

        // R4.4: passing doesn't approve by itself.
        Assert.Equal(PhaseStatus.Draft, req.Status);
        Assert.True(req.ShowApprove);
        Assert.Equal("Quiz passed", req.ApprovalCheck!.Quiz.ProgressText);

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));
        Assert.Equal(PhaseStatus.Approved, req.Status);
        Assert.Null(req.ApprovalCheck);

        ws.Unapprove(SpecPhase.Requirements);
        var runs = _llm.CallCount;
        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));
        Assert.Equal(runs, _llm.CallCount);
    }

    [Fact]
    public async Task ChangedDocument_AsksAgain()
    {
        using var ws = Open(_checks);
        await ws.ApproveAsync(SpecPhase.Requirements);
        PassQuiz(ws[SpecPhase.Requirements].ApprovalCheck!);
        await ws.ApproveAsync(SpecPhase.Requirements);
        ws.Unapprove(SpecPhase.Requirements);

        File.WriteAllText(Path.Combine(Folder, "requirements.md"), Requirements + "- **R1.3** Remove.\n");

        Assert.False(await ws.ApproveAsync(SpecPhase.Requirements));
        Assert.NotNull(ws[SpecPhase.Requirements].ApprovalCheck);
    }

    [Fact]
    public async Task ReviewOff_ApprovesWithoutAQuestion()
    {
        _policy.Set(ReviewMode.Off, largeFiles: 20);
        using var ws = Open(_checks);

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));
        Assert.Null(ws[SpecPhase.Requirements].ApprovalCheck);
        Assert.Equal(0, _llm.CallCount);
    }

    [Fact]
    public async Task NoChecks_ApprovesAsBefore()
    {
        using var ws = Open(null);

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));
    }

    [Fact]
    public async Task ApprovingAgainWhileAsked_FocusesTheSameQuestion()
    {
        using var ws = Open(_checks);
        await ws.ApproveAsync(SpecPhase.Requirements);
        var check = ws[SpecPhase.Requirements].ApprovalCheck!;
        var focused = 0;
        check.FocusRequested += (_, _) => focused++;

        Assert.False(await ws.ApproveAsync(SpecPhase.Requirements));

        Assert.Same(check, ws[SpecPhase.Requirements].ApprovalCheck);
        Assert.Equal(1, focused);
    }
}

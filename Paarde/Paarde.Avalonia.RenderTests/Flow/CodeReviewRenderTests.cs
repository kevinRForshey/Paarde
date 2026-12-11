using Avalonia.Controls;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Review;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/enforced-code-review T17, T20 (NFR-4): the review controls render with no binding errors.
// They're hosted in their own window, with questions from a stub, so no agent ever runs.
[Collection("Flow render")]
public class CodeReviewRenderTests(FlowRenderSession session)
{
    private static readonly ReviewQuestion Question = new(
        "src/list.cs", "Which method adds an item?", ["Add", "Remove", "Clear", "Find"], 0, "Add appends to the list.", 2, 4, QuestionSource.Local);

    [Fact]
    public Task ReviewControls_RenderWithoutBindingErrors() => session.RunAsync(async () =>
    {
        var policy = App.GetService<IReviewPolicyProvider>();
        var results = App.GetService<IPromptResultStore>();
        try
        {
            await policy.SaveLocalAsync(ReviewPolicy.Default with { Mode = ReviewMode.Required });
            session.ClearBindingErrors();

            // The Build step's review list, with one file to tick.
            results.SetResult("tutorial", [new ProposedFileChangeViewModel("src/list.cs", "a\nb\nc\nd\n", "a\n")], session.ProjectFolder);
            await FlowRenderSession.SettleAsync();
            var review = App.GetService<CodeReviewViewModel>();
            review.CanApplyAll();
            Assert.Single(review.Items);
            review.SelectedItem = review.Items[0];
            var reviewView = await ShowAsync(new CodeReviewView { DataContext = review });
            Assert.Equal("0 of 1 file reviewed", review.ProgressText);
            Assert.True(reviewView.GetVisualDescendants().OfType<CheckBox>().Single().IsEffectivelyVisible);

            review.Items[0].IsReviewed = true;
            await FlowRenderSession.SettleAsync();
            Assert.Equal("1 of 1 file reviewed", review.ProgressText);

            // A question, as a local fallback (the note and Ask the agent again show).
            var question = new ReviewQuestionViewModel(_ => Task.FromResult(new QuestionPool([Question], UsedFallback: true, null)));
            await question.LoadAsync();
            var questionView = await ShowAsync(new ReviewQuestionControl { DataContext = question });
            question.Choose(1);
            await question.SubmitCommand.ExecuteAsync(null);
            await FlowRenderSession.SettleAsync();
            Assert.True(questionView.FindDescendant<TextBlock>("FeedbackText")!.IsEffectivelyVisible);

            // Blocked: no question could be made.
            var blocked = new ReviewQuestionViewModel(_ => Task.FromResult(new QuestionPool([], false, "The agent didn't answer.")));
            await blocked.LoadAsync();
            await ShowAsync(new ReviewQuestionControl { DataContext = blocked });
            Assert.True(blocked.IsBlocked);

            // The Spec step's approval question.
            var checks = new SpecApprovalChecks(policy, new StubQuestions(), new Random(1));
            var requirements = Path.Combine(session.ProjectFolder, "specs", "todo", "requirements.md");
            var check = new SpecApprovalCheckViewModel(checks, SpecPhase.Requirements, requirements, "specs/todo/requirements.md",
                File.ReadAllText(requirements), session.ProjectFolder, () => Task.CompletedTask);
            await check.Quiz.LoadAsync();
            await ShowAsync(new SpecApprovalCheckControl { DataContext = check });
            check.FocusCommand.Execute(null);
            await FlowRenderSession.SettleAsync();

            // specs/clean-flow-ui T20 (R4.12): a large change built from a spec asks a quiz about each
            // spec document. Its own view model, policy and questions, so the app's review stays off.
            var specReview = new CodeReviewViewModel(App.GetService<TutorialViewModel>(), new ReviewRenderStubs.Policy(ReviewMode.Required, largeFiles: 1),
                new ReviewRenderStubs.Questions(), results, App.GetService<IRunSessionStore>(), App.GetService<IUiDispatcher>(), new Random(1));
            results.SetResult("spec tutorial", [new ProposedFileChangeViewModel("src/list.cs", "a\n", "b\n"), new ProposedFileChangeViewModel("src/item.cs", "a\n", "b\n")], session.ProjectFolder);
            await FlowRenderSession.SettleAsync();
            specReview.SetActiveSpec(SpecFolder.ForFolder(Path.Combine(session.ProjectFolder, "specs", "todo")));
            specReview.CanApplyAll();
            await FlowRenderSession.SettleAsync();
            var specRow = specReview.Items.First(i => i.HasQuiz);
            specReview.SelectedItem = specRow;
            var specView = await ShowAsync(new CodeReviewView { DataContext = specReview }, width: 900);
            Assert.True(specView.GetVisualDescendants().OfType<ReviewQuizControl>().Single().IsEffectivelyVisible);
            Assert.Equal("Question 1 of 3", specRow.Quiz!.ProgressText);
            session.SaveScreenshot("Code review, spec quiz", (Window)specView.GetVisualRoot()!);

            Assert.True(session.BindingErrors.Count == 0, string.Join(Environment.NewLine, session.BindingErrors));
        }
        finally
        {
            results.SetResult(string.Empty, [], session.ProjectFolder);
            await policy.SaveLocalAsync(ReviewPolicy.Default);
            await FlowRenderSession.SettleAsync();
        }
    });

    // NFR-4: below 900 px the review moves above the changes.
    [Fact]
    public Task BuildStep_NarrowWidth_StacksTheReviewAboveTheChanges() => session.RunAsync(async () =>
    {
        var view = new BuildStepView();
        await ShowAsync(view);
        var host = view.FindDescendant<ContentControl>("CodeReviewHost")!;

        view.ApplyWidth(700);
        Assert.Equal((0, 2), (Grid.GetRow(host), Grid.GetColumnSpan(host)));
        Assert.Equal(1, Grid.GetRow(view.FindDescendant<ContentControl>("ChangesHost")!));

        view.ApplyWidth(1300);
        Assert.Equal((0, 1, 360d), (Grid.GetColumn(host), Grid.GetColumnSpan(host), host.Width));
        Assert.Equal(1, Grid.GetColumn(view.FindDescendant<ContentControl>("ChangesHost")!));
    });

    private static async Task<T> ShowAsync<T>(T content, double width = 520) where T : Control
    {
        var window = new Window { Content = content, Width = width, Height = 720 };
        window.Show();
        await FlowRenderSession.SettleAsync();
        return content;
    }

    private sealed class StubQuestions : IReviewQuestionService
    {
        public int RunCount => 0;

        public Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> GenerateAsync(IReadOnlyList<ReviewQuestionRequest> requests, string workingDirectory, bool refresh = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>>(
                requests.ToDictionary(r => r, r => new QuestionPool([Question with { FilePath = r.Input.FilePath }], false, null)));
    }
}

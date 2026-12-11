using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.RenderTests.Flow;

// Review questions and policy for render tests, so no agent ever runs and the app's own review
// setting is left alone.
internal static class ReviewRenderStubs
{
    // specs/clean-flow-ui T20: three distinct questions, so a quiz shows its full length.
    public static IReadOnlyList<ReviewQuestion> QuestionsFor(string path) =>
    [
        new(path, "Which method adds an item?", ["Add", "Remove", "Clear", "Find"], 0, "Add appends to the list.", 2, 4, QuestionSource.Llm),
        new(path, "Who can add a todo?", ["Users", "Admins only", "Nobody", "The agent"], 0, "R1.1 says users can.", 3, 5, QuestionSource.Llm),
        new(path, "What does R1 cover?", ["Adding", "Deleting", "Sorting", "Exporting"], 0, "R1 is about adding.", 3, 3, QuestionSource.Llm),
    ];

    public static SpecApprovalCheckViewModel ApprovalCheck(string projectFolder, SpecPhase phase, string relativePath, string text)
    {
        var checks = new SpecApprovalChecks(new Policy(ReviewMode.Required), new Questions(), new Random(1));
        var check = new SpecApprovalCheckViewModel(checks, phase, Path.Combine(projectFolder, relativePath), relativePath,
            text, projectFolder, () => Task.CompletedTask);
        _ = check.Quiz.LoadAsync();
        return check;
    }

    internal sealed class Questions : IReviewQuestionService
    {
        public int RunCount => 0;

        public Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> GenerateAsync(IReadOnlyList<ReviewQuestionRequest> requests, string workingDirectory, bool refresh = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>>(
                requests.ToDictionary(r => r, r => new QuestionPool(QuestionsFor(r.Input.FilePath), false, null)));
    }

    internal sealed class Policy(ReviewMode mode, int largeFiles = ReviewPolicy.DefaultLargeFileThreshold) : IReviewPolicyProvider
    {
        public ReviewPolicy Local { get; } = new(mode, largeFiles, ReviewPolicy.DefaultLargeLineThreshold);

        public RepoReviewPolicy? Repo => null;

        public ReviewPolicy Effective => Local;

        public event EventHandler? PolicyChanged
        {
            add { }
            remove { }
        }

        public Task RefreshAsync() => Task.CompletedTask;

        public Task SaveLocalAsync(ReviewPolicy policy) => Task.CompletedTask;
    }
}

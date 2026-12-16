using Paarde.Core.Review;
using Paarde.Core.Specs;

namespace Paarde.Presentation.Contracts.Services;

// One file (or whole spec document) to get questions for. ChangeSet is every file in the review,
// used for a new file's local distractors.
public sealed record ReviewQuestionRequest(ReviewInput Input, SpecPhase? Phase, bool WholeDocument, IReadOnlyList<ReviewInput> ChangeSet);

// The question pool for one file. Empty Questions means blocked (R3.10), with Problem saying why.
// UsedFallback is true when the LLM run failed and the pool is local questions (R3.9).
public sealed record QuestionPool(IReadOnlyList<ReviewQuestion> Questions, bool UsedFallback, string? Problem)
{
    public bool IsBlocked => Questions.Count == 0;
}

// specs/enforced-code-review T11: questions for the review. Never throws for a runner failure;
// that becomes a fallback or a blocked pool.
public interface IReviewQuestionService
{
    // Pools are cached by (path, content hash). refresh skips the cache for these requests
    // (Try again, or a used-up pool).
    Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> GenerateAsync(IReadOnlyList<ReviewQuestionRequest> requests, string workingDirectory, bool refresh = false, CancellationToken cancellationToken = default);

    // How many LLM runs this service made, for the review record (R3.12).
    int RunCount { get; }
}

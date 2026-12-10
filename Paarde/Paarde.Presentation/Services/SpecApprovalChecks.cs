using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/enforced-code-review R4.2, R4.3: whether approving a spec phase needs a question first, and
// which documents already passed one. Passes are kept in memory only: spec.json is committed, and
// answering a question is a local, per-person fact (design: spec approval questions).
public sealed class SpecApprovalChecks(IReviewPolicyProvider policy, IReviewQuestionService questions, Random? random = null)
{
    private readonly Dictionary<string, string> _passed = new(StringComparer.Ordinal);

    public Random Random { get; } = random ?? Random.Shared;

    public bool IsEnforced => policy.Effective.IsEnforced;

    // R1.5, R8.4, R8.6: for the Spec step's header.
    public string? BadgeText => policy.BadgeText();

    public string? PolicyProblem => policy.PolicyProblem();

    public event EventHandler? PolicyChanged
    {
        add => policy.PolicyChanged += value;
        remove => policy.PolicyChanged -= value;
    }

    public static string HashOf(SpecPhase phase, string text) => SpecContentHash.ComputeFor(phase, text);

    // R4.3: a document that hasn't changed since its last passed question isn't asked about again.
    public bool IsRequired(string documentPath, SpecPhase phase, string text) =>
        IsEnforced && !(_passed.TryGetValue(Key(documentPath), out var hash) && hash == HashOf(phase, text));

    public void MarkPassed(string documentPath, SpecPhase phase, string text) => _passed[Key(documentPath)] = HashOf(phase, text);

    public async Task<QuestionPool> LoadPoolAsync(string relativePath, SpecPhase phase, string text, string projectFolder, bool refresh)
    {
        var request = new ReviewQuestionRequest(new ReviewInput(relativePath, text, text), phase, WholeDocument: true, []);
        var pools = await questions.GenerateAsync([request], projectFolder, refresh);
        return pools.TryGetValue(request, out var pool) ? pool : new QuestionPool([], false, "No question could be made for this document.");
    }

    private static string Key(string path) => Path.GetFullPath(path);
}

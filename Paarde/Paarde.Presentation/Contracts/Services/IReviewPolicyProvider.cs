using Paarde.Core.Review;

namespace Paarde.Presentation.Contracts.Services;

// specs/enforced-code-review R1.3, R1.6, R8: the review rules in force right now. Local is what
// Settings holds, Repo is the open project's .paarde/review-policy.json (null when there's none),
// and Effective is the stricter of the two. PolicyChanged is raised on the UI thread whenever any
// of them changes (a Settings edit, another project, the policy file changing on disk).
public interface IReviewPolicyProvider
{
    ReviewPolicy Local { get; }

    RepoReviewPolicy? Repo { get; }

    ReviewPolicy Effective { get; }

    event EventHandler? PolicyChanged;

    // Re-reads the local settings and the project's policy file.
    Task RefreshAsync();

    // Saves the local settings and raises PolicyChanged.
    Task SaveLocalAsync(ReviewPolicy policy);
}

public static class ReviewPolicyProviderExtensions
{
    // The mode is in force because of the project's policy, not the local setting (R8.4).
    public static bool ModeFromRepo(this IReviewPolicyProvider provider) =>
        provider.Repo?.MinimumMode is { } min && min > provider.Local.Mode;

    // "Review enforced · Super strict" or "Review enforced by project · Required" (R1.5, R8.4).
    // Null when review isn't enforced.
    public static string? BadgeText(this IReviewPolicyProvider provider) =>
        provider.Effective.IsEnforced
            ? $"Review enforced{(provider.ModeFromRepo() ? " by project" : string.Empty)} · {ReviewRecord.ModeLabel(provider.Effective.Mode)}"
            : null;

    // R8.6: why the project's policy file was ignored, for the warning InfoBar.
    public static string? PolicyProblem(this IReviewPolicyProvider provider) => provider.Repo?.Problem;
}

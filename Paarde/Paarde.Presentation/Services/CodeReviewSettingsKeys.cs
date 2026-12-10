namespace Paarde.Presentation.Services;

// specs/enforced-code-review R1.3: shared between the Settings page (where these are edited) and
// ReviewPolicyProvider (where they're read), so the two can't drift apart.
public static class CodeReviewSettingsKeys
{
    public const string Mode = "CodeReviewMode";

    public const string LargeFileThreshold = "CodeReviewLargeFileThreshold";

    public const string LargeLineThreshold = "CodeReviewLargeLineThreshold";

    public const string CommitTrailer = "CodeReviewCommitTrailer";
}

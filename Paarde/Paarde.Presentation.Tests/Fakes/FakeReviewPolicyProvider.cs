using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeReviewPolicyProvider : IReviewPolicyProvider
{
    public ReviewPolicy Local { get; private set; } = ReviewPolicy.Default;

    public RepoReviewPolicy? Repo { get; private set; }

    public ReviewPolicy Effective => ReviewPolicyFile.Merge(Local, Repo);

    public int RefreshCallCount { get; private set; }

    public event EventHandler? PolicyChanged;

    public Task RefreshAsync()
    {
        RefreshCallCount++;
        PolicyChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task SaveLocalAsync(ReviewPolicy policy)
    {
        Set(policy);
        return Task.CompletedTask;
    }

    public void Set(ReviewPolicy local, RepoReviewPolicy? repo = null)
    {
        Local = local;
        Repo = repo;
        PolicyChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Set(ReviewMode mode, int largeFiles = ReviewPolicy.DefaultLargeFileThreshold) =>
        Set(new ReviewPolicy(mode, largeFiles, ReviewPolicy.DefaultLargeLineThreshold));
}

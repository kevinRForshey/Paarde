using Paarde.Core.Review;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Review;

// specs/enforced-code-review T8a (Core half).
public class ReviewPolicyFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;

    public void Dispose() => TempDirectory.Delete(_dir);

    [Fact]
    public void NoFileNoPolicy()
    {
        Assert.Null(ReviewPolicyFile.Read(_dir));
        Assert.Null(ReviewPolicyFile.Read(null));
    }

    [Fact]
    public void WriteThenReadRoundTrips()
    {
        ReviewPolicyFile.Write(_dir, new ReviewPolicy(ReviewMode.SuperStrict, 5, 300, true));

        var repo = ReviewPolicyFile.Read(_dir);

        Assert.Equal(new RepoReviewPolicy(ReviewMode.SuperStrict, 5, 300, true), repo);
        Assert.False(File.Exists(ReviewPolicyFile.PathIn(_dir) + ".tmp"));
        Assert.Contains("\"minimumMode\": \"superStrict\"", File.ReadAllText(ReviewPolicyFile.PathIn(_dir)));
    }

    [Fact]
    public void ParseIgnoresKeyCaseAndBadThresholds()
    {
        var repo = ReviewPolicyFile.Parse("{ \"MinimumMode\": \"Required\", \"largeFileThreshold\": 0, \"largeLineThreshold\": \"x\", // note\n }");

        Assert.Equal(new RepoReviewPolicy(ReviewMode.Required), repo);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"minimumMode\":\"lax\"}")]
    [InlineData("{\"minimumMode\":3}")]
    public void MalformedFailsClosedToRequired(string text)
    {
        var repo = ReviewPolicyFile.Parse(text);

        Assert.Equal(ReviewMode.Required, repo.MinimumMode);
        Assert.NotNull(repo.Problem);
    }

    [Fact]
    public void MergeIsAFloor()
    {
        var local = new ReviewPolicy(ReviewMode.Required, 20, 1000);

        Assert.Same(local, ReviewPolicyFile.Merge(local, null));
        Assert.Equal(new ReviewPolicy(ReviewMode.SuperStrict, 10, 1000, true), ReviewPolicyFile.Merge(local, new(ReviewMode.SuperStrict, 10, 5000, true)));
        Assert.Equal(new ReviewPolicy(ReviewMode.Required, 20, 1000, true), ReviewPolicyFile.Merge(local with { CommitTrailer = true }, new(ReviewMode.Off, CommitTrailer: false)));
    }

    [Theory]
    [InlineData("off", ReviewMode.Off)]
    [InlineData(" Required ", ReviewMode.Required)]
    [InlineData("super-strict", ReviewMode.SuperStrict)]
    [InlineData("superStrict", ReviewMode.SuperStrict)]
    [InlineData("nope", null)]
    [InlineData(null, null)]
    public void ParsesModeNames(string? text, ReviewMode? mode) => Assert.Equal(mode, ReviewPolicyFile.ParseMode(text));
}

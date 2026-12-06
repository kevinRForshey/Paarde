using Paarde.Core.Git;

namespace Paarde.Core.Tests.Git;

public class GitServiceArgumentsTests
{
    private sealed class RecordingGitCli : IGitCli
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public List<string?> Inputs { get; } = [];

        public Task<GitResult> RunAsync(string workingDirectoryPath, IReadOnlyList<string> arguments, string? standardInput = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            GitArgumentGuard.EnsureSafe(arguments);
            Calls.Add(arguments.ToList());
            Inputs.Add(standardInput);
            return Task.FromResult(new GitResult(0, string.Empty, string.Empty));
        }
    }

    [Theory]
    [InlineData("reset", "--hard")]
    [InlineData("clean", "-fd")]
    [InlineData("checkout", "--", "a.cs")]
    [InlineData("push", "--force")]
    [InlineData("push", "-f")]
    [InlineData("push", "origin", "+main")]
    [InlineData("push", "--force-with-lease")]
    [InlineData("branch", "-D", "x")]
    [InlineData("rm", "a.cs")]
    [InlineData("stash")]
    public void Guard_RejectsDestructiveCommands(params string[] arguments) =>
        Assert.Throws<InvalidOperationException>(() => GitArgumentGuard.EnsureSafe(arguments));

    [Fact]
    public void Guard_AllowsDashPathsAfterSeparator() => GitArgumentGuard.EnsureSafe(["add", "--", "-f", "+x"]);

    // NFR guard: every operation the service exposes passes the guard with ordinary input.
    [Fact]
    public async Task EveryServiceOperation_UsesOnlySafeArguments()
    {
        var cli = new RecordingGitCli();
        var service = new GitService(cli);
        var dir = Path.GetTempPath();

        await service.GetStateAsync(dir);
        await service.GetHeadContentAsync(dir, "a.cs");
        await service.StageAsync(dir, ["a.cs"]);
        await service.UnstageAsync(dir, ["a.cs"], hasCommits: true);
        await service.UnstageAsync(dir, ["a.cs"], hasCommits: false);
        await service.InitAsync(dir);
        await service.CreateBranchAsync(dir, "spec/x");
        await service.CommitAsync(dir, "Subject\n\nBody");
        await service.PushAsync(dir, "spec/x", hasUpstream: false);
        await service.PushAsync(dir, "spec/x", hasUpstream: true);

        Assert.Contains(cli.Calls, c => c.SequenceEqual(["restore", "--staged", "--", "a.cs"]));
        Assert.Contains(cli.Calls, c => c.SequenceEqual(["rm", "--cached", "--quiet", "-r", "--", "a.cs"]));
        Assert.Contains(cli.Calls, c => c.SequenceEqual(["switch", "-c", "spec/x"]));
        Assert.Contains(cli.Calls, c => c.SequenceEqual(["push", "-u", "origin", "spec/x"]));
        Assert.Contains("Subject\n\nBody", cli.Inputs);
    }

    [Fact]
    public async Task CreateBranch_RejectsNamesStartingWithDash()
    {
        var cli = new RecordingGitCli();

        var result = await new GitService(cli).CreateBranchAsync(Path.GetTempPath(), "-oops");

        Assert.False(result.Succeeded);
        Assert.Empty(cli.Calls);
    }
}

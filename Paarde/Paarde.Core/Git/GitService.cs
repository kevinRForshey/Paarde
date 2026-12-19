namespace Paarde.Core.Git;

public sealed class GitService(IGitCli gitCli) : IGitService
{
    public GitService()
        : this(new GitCli())
    {
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        var result = await gitCli.RunAsync(Environment.CurrentDirectory, ["--version"], cancellationToken: cancellationToken);
        return result.Succeeded;
    }

    public async Task<GitRepositoryState> GetStateAsync(string workingDirectoryPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return GitRepositoryState.NotARepository;
        }

        var result = await gitCli.RunAsync(workingDirectoryPath,
            ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all"], cancellationToken: cancellationToken);

        return result.Succeeded ? GitStatusV2Parser.Parse(result.StandardOutput) : GitRepositoryState.NotARepository;
    }

    public async Task<IReadOnlyList<string>?> ListFilesAsync(string workingDirectoryPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return null;
        }

        var result = await gitCli.RunAsync(workingDirectoryPath, ["ls-files", "-z", "--cached", "--others", "--exclude-standard"],
            cancellationToken: cancellationToken);
        return result.Succeeded
            ? result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList()
            : null;
    }

    public async Task<string?> GetHeadContentAsync(string workingDirectoryPath, string relativePath, CancellationToken cancellationToken = default)
    {
        var result = await gitCli.RunAsync(workingDirectoryPath, ["show", $"HEAD:{relativePath.Replace('\\', '/')}"],
            cancellationToken: cancellationToken);
        return result.Succeeded ? result.StandardOutput : null;
    }

    public Task<GitResult> StageAsync(string workingDirectoryPath, IReadOnlyList<string> relativePaths, CancellationToken cancellationToken = default) =>
        relativePaths.Count == 0
            ? Task.FromResult(new GitResult(0, string.Empty, string.Empty))
            : gitCli.RunAsync(workingDirectoryPath, ["add", "--", .. relativePaths], cancellationToken: cancellationToken);

    // Before the first commit there's no HEAD to restore from, so unstaging removes the paths from
    // the index instead (the files stay on disk).
    public Task<GitResult> UnstageAsync(string workingDirectoryPath, IReadOnlyList<string> relativePaths, bool hasCommits,
        CancellationToken cancellationToken = default)
    {
        if (relativePaths.Count == 0)
        {
            return Task.FromResult(new GitResult(0, string.Empty, string.Empty));
        }

        string[] arguments = hasCommits
            ? ["restore", "--staged", "--", .. relativePaths]
            : ["rm", "--cached", "--quiet", "-r", "--", .. relativePaths];
        return gitCli.RunAsync(workingDirectoryPath, arguments, cancellationToken: cancellationToken);
    }

    public Task<GitResult> InitAsync(string workingDirectoryPath, CancellationToken cancellationToken = default) =>
        gitCli.RunAsync(workingDirectoryPath, ["init"], cancellationToken: cancellationToken);

    public async Task<bool> IsValidBranchNameAsync(string workingDirectoryPath, string branchName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(branchName) || branchName.StartsWith('-'))
        {
            return false;
        }

        var result = await gitCli.RunAsync(workingDirectoryPath, ["check-ref-format", "--branch", branchName],
            cancellationToken: cancellationToken);
        return result.Succeeded;
    }

    public async Task<GitResult> CreateBranchAsync(string workingDirectoryPath, string branchName, CancellationToken cancellationToken = default)
    {
        if (!await IsValidBranchNameAsync(workingDirectoryPath, branchName, cancellationToken))
        {
            return GitResult.Failure($"'{branchName}' isn't a valid branch name.");
        }

        return await gitCli.RunAsync(workingDirectoryPath, ["switch", "-c", branchName], cancellationToken: cancellationToken);
    }

    public Task<GitResult> CommitAsync(string workingDirectoryPath, string message, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(message)
            ? Task.FromResult(GitResult.Failure("The commit message is empty."))
            : gitCli.RunAsync(workingDirectoryPath, ["commit", "-F", "-"], standardInput: message,
                timeout: TimeSpan.FromMinutes(5), cancellationToken: cancellationToken);

    public Task<GitResult> PushAsync(string workingDirectoryPath, string branchName, bool hasUpstream, CancellationToken cancellationToken = default)
    {
        string[] arguments = hasUpstream ? ["push"] : ["push", "-u", "origin", branchName];
        return gitCli.RunAsync(workingDirectoryPath, arguments, timeout: TimeSpan.FromMinutes(5), cancellationToken: cancellationToken);
    }
}

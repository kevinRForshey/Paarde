using Paarde.Core.Git;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeFlowPageAdapterFactory : IFlowPageAdapterFactory
{
    public Dictionary<object, IFlowStepPage> Pages { get; } = new();

    public void Initialize(IFlowCoordinator coordinator)
    {
    }

    public IFlowStepPage? Create(object viewModel, IFlowCoordinator coordinator) =>
        Pages.TryGetValue(viewModel, out var page) ? page : null;
}

public class FakeFlowSpecSource : IFlowSpecSource
{
    public string? OpenSpecPath { get; set; } = "/repo/specs/demo/tasks.md";

    public string? OpenSpecDisplayName { get; set; } = "demo";

    public List<string> Open { get; } = new();

    public List<string> Done { get; } = new();

    public IReadOnlyList<string> GetOpenItemTitles() => Open;

    public IReadOnlyList<string> GetDoneItemTitles() => Done;
}

public class FakePromptLauncher : IPromptLauncher
{
    public List<PromptLaunchRequest> Requests { get; } = new();

    public void LoadLaunchRequest(PromptLaunchRequest request) => Requests.Add(request);
}

public class FakeGitService : IGitService
{
    public GitRepositoryState State { get; set; } = GitRepositoryState.NotARepository;

    public List<string> Calls { get; } = new();

    public Queue<GitResult> Results { get; } = new();

    public string? LastCommitMessage { get; private set; }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task<GitRepositoryState> GetStateAsync(string workingDirectory, CancellationToken cancellationToken = default) => Task.FromResult(State);

    public Task<string?> GetHeadContentAsync(string workingDirectory, string relativePath, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public Task<GitResult> StageAsync(string workingDirectory, IReadOnlyList<string> paths, CancellationToken cancellationToken = default) =>
        Record($"stage {string.Join(',', paths)}");

    public Task<GitResult> UnstageAsync(string workingDirectory, IReadOnlyList<string> paths, bool hasCommits, CancellationToken cancellationToken = default) =>
        Record($"unstage {string.Join(',', paths)}");

    public Task<GitResult> InitAsync(string workingDirectory, CancellationToken cancellationToken = default) => Record("init");

    public Task<bool> IsValidBranchNameAsync(string workingDirectory, string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public Task<GitResult> CreateBranchAsync(string workingDirectory, string name, CancellationToken cancellationToken = default) =>
        Record($"branch {name}");

    public Task<GitResult> CommitAsync(string workingDirectory, string message, CancellationToken cancellationToken = default)
    {
        LastCommitMessage = message;
        return Record("commit");
    }

    public Task<GitResult> PushAsync(string workingDirectory, string branchName, bool hasUpstream, CancellationToken cancellationToken = default) =>
        Record($"push {branchName} {hasUpstream}");

    private Task<GitResult> Record(string call)
    {
        Calls.Add(call);
        return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : new GitResult(0, string.Empty, string.Empty));
    }
}

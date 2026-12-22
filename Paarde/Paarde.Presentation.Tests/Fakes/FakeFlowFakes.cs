using Paarde.Core.Specs;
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

    // Open tasks with IDs; when empty, GetBuildContext returns null and the titles in Open are used.
    public List<BuildTask> Tasks { get; } = new();

    public bool CanBuild { get; set; } = true;

    public string? BuildBlockedReason { get; set; }

    // The gate's suggested phase, which is its BlockingPhase while CanBuild is false.
    public SpecPhase SuggestedPhase { get; set; } = SpecPhase.Tasks;

    public string? RequirementsText { get; set; }

    public string? DesignText { get; set; }

    public List<string> MarkedDone { get; } = new();

    // The open spec's folder, as GetBuildContext reports it.
    public string SpecFolderPath { get; set; } = "/repo/specs/demo";

    public SpecBuildContext? GetBuildContext()
    {
        if (Tasks.Count == 0 && CanBuild)
        {
            return null;
        }

        var spec = SpecFolder.ForFolder(SpecFolderPath);
        var phases = Enum.GetValues<SpecPhase>().Select(p => new PhaseState(p, PhaseStatus.Approved, false, null, false, null)).ToList();
        var gate = new GateResult(SpecKind.Full, phases, SuggestedPhase, CanBuild, BuildBlockedReason, Tasks.Count, Tasks.Count + Done.Count);
        return new SpecBuildContext(spec, gate, Tasks.ToList(), RequirementsText, DesignText);
    }

    public IReadOnlyList<BuildTask> ResolveTasks(IReadOnlyList<string> ids) =>
        ids.Select(id => Tasks.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OfType<BuildTask>()
            .Distinct()
            .ToList();

    public Task<int> MarkTasksDoneAsync(IReadOnlyList<string> ids)
    {
        var tasks = ResolveTasks(ids);
        foreach (var task in tasks)
        {
            Tasks.Remove(task);
            Open.Remove(task.Title);
            Done.Add(task.Title);
            MarkedDone.Add(task.Id);
            _doneTasks.Add(task);
        }

        return Task.FromResult(tasks.Count);
    }

    public List<string> MarkedOpen { get; } = new();

    private readonly List<BuildTask> _doneTasks = new();

    public Dictionary<string, string> ReopenNotes { get; } = new();

    public async Task<int> ReopenTasksAsync(IReadOnlyDictionary<string, string> notesById)
    {
        var reopened = await MarkTasksOpenAsync(notesById.Keys.ToList());
        foreach (var (id, note) in notesById.Where(n => MarkedOpen.Contains(n.Key)))
        {
            ReopenNotes[id] = note;
        }

        return reopened;
    }

    public Task<int> MarkTasksOpenAsync(IReadOnlyList<string> ids)
    {
        var reopened = ids.Where(id => MarkedDone.Remove(id)).ToList();
        MarkedOpen.AddRange(reopened);
        foreach (var task in _doneTasks.Where(t => reopened.Contains(t.Id)).Reverse().ToList())
        {
            _doneTasks.Remove(task);
            Done.Remove(task.Title);
            Open.Insert(0, task.Title);
            Tasks.Insert(0, task);
        }

        return Task.FromResult(reopened.Count);
    }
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

    // Null: not a repository, so callers walk the folder.
    public IReadOnlyList<string>? ListedFiles { get; set; }

    public Task<IReadOnlyList<string>?> ListFilesAsync(string workingDirectory, CancellationToken cancellationToken = default) =>
        Task.FromResult(ListedFiles);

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

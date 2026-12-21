using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T20 (R9.1-R9.8, AC-10, AC-11), over the real sessions, snapshot (the non-git
// fallback: the host's folder isn't a repo) and trace store, with a fake spec.
public sealed class ManualTaskServiceTests : IDisposable
{
    private readonly FakeReviewPolicyProvider _policy = new();
    private readonly PresentationHost _host;
    private readonly FakeFlowSpecSource _spec = new();
    private readonly OpenedFiles _documents = new();
    private readonly string _project;
    private readonly string _specFolder;
    private readonly BuildTask _t2 = new("T2", "Rename `src/A.cs` to something clearer", ["R1.2"]);

    public ManualTaskServiceTests()
    {
        _host = new PresentationHost(services => services.AddSingleton<IReviewPolicyProvider>(_policy));
        _project = _host.MakeProject("src/A.cs", "src/B.cs");
        _specFolder = Directory.CreateDirectory(Path.Combine(_project, "specs", "demo")).FullName;
        File.SetLastWriteTimeUtc(Path.Combine(_project, "src", "A.cs"), DateTime.UtcNow.AddHours(-1));
        File.SetLastWriteTimeUtc(Path.Combine(_project, "src", "B.cs"), DateTime.UtcNow.AddHours(-1));
        _spec.SpecFolderPath = _specFolder;
        _spec.Tasks.Add(_t2);
        _spec.Tasks.Add(new BuildTask("T3", "Something else", []));
        _host.Get<IWorkingDirectoryContext>().SetCurrent(_project);
    }

    public void Dispose() => _host.Dispose();

    private ManualTaskService Create() => new(
        _host.Get<IWorkingDirectoryContext>(), _host.Get<IWorkModeService>(), _host.Get<IWorkingTreeSnapshot>(),
        _host.Get<ITraceStore>(), _spec, _host.Dialogs, _host.Settings, _host.Get<AgentSessions>(), _documents, _host.Get<INavigationService>());

    private void Edit(string file) => File.WriteAllText(Path.Combine(_project, file), "changed\n");

    [Fact]
    public async Task Start_OpensTheTasksFiles_InCodeMode_AndSurvivesARestart()
    {
        var service = Create();
        await service.Loaded;

        Assert.True(await service.StartAsync(_t2));

        Assert.True(_host.Get<IWorkModeService>().IsCode);
        Assert.Equal([Path.Combine(_project, "src", "A.cs")], _documents.Opened);
        Assert.Equal("T2", service.Active!.TaskId);
        Assert.Equal(["R1.2"], service.Active.RequirementIds);

        // AC-11: a new service (a restart) reloads it for the folder.
        var restarted = Create();
        await restarted.Loaded;
        Assert.Equal("T2", restarted.Active?.TaskId);
    }

    [Fact]
    public async Task AC10_MarkDone_TicksTheTask_TracesTheFile_AndGoesBackToSpec()
    {
        var service = Create();
        await service.Loaded;
        await service.StartAsync(_t2);
        Edit("src/A.cs");

        Assert.True(await service.MarkDoneAsync());

        Assert.Equal(["T2"], _spec.MarkedDone);
        var entry = Assert.Single(TraceFile.Read(_specFolder));
        Assert.Equal(("T2", "src/A.cs"), (entry.TaskId, entry.Path));
        Assert.StartsWith("manual-", entry.ApplyId);
        Assert.False(_host.Get<IWorkModeService>().IsCode);
        Assert.Null(service.Active);

        var restarted = Create();
        await restarted.Loaded;
        Assert.Null(restarted.Active);
    }

    [Fact]
    public async Task MarkDone_WithReviewRequired_WaitsForEveryFileToBeTicked()
    {
        _policy.Set(ReviewMode.Required);
        var service = Create();
        await service.Loaded;
        await service.StartAsync(_t2);
        Edit("src/A.cs");

        Assert.False(await service.MarkDoneAsync());
        Assert.True(service.IsAwaitingReview);
        var code = _host.Get<AgentSessions>().Code;
        Assert.False(code.CodeReview.CanApplyAll()); // also runs the debounced re-plan the UI timer would
        var item = Assert.Single(code.CodeReview.Items);
        Assert.False(await service.MarkDoneAsync());
        Assert.Empty(_spec.MarkedDone);

        item.IsReviewed = true;
        Assert.True(await service.MarkDoneAsync());

        Assert.Equal(["T2"], _spec.MarkedDone);
        Assert.Empty(code.Review.Files);
    }

    [Fact]
    public async Task MarkDone_OnATaskThatIsGone_SaysSo_AndChangesNothing()
    {
        var service = Create();
        await service.Loaded;
        await service.StartAsync(_t2);
        Edit("src/A.cs");
        _spec.Tasks.Remove(_t2);

        Assert.False(await service.MarkDoneAsync());

        Assert.Contains("T2", _host.Dialogs.LastInfoMessage);
        Assert.Empty(TraceFile.Read(_specFolder));
        Assert.NotNull(service.Active);
    }

    [Fact]
    public async Task Stop_LeavesTheTaskOpen_AndNoTrace()
    {
        var service = Create();
        await service.Loaded;
        await service.StartAsync(_t2);
        Edit("src/A.cs");

        await service.StopAsync();

        Assert.Null(service.Active);
        Assert.Empty(_spec.MarkedDone);
        Assert.Empty(TraceFile.Read(_specFolder));
    }

    [Fact]
    public async Task StartingAnother_WithChanges_AsksFirst()
    {
        var service = Create();
        await service.Loaded;
        await service.StartAsync(_t2);
        Edit("src/A.cs");

        _host.Dialogs.ConfirmResultToReturn = false;
        Assert.False(await service.StartAsync(_spec.Tasks[1]));
        Assert.Equal("T2", service.Active!.TaskId);

        _host.Dialogs.ConfirmResultToReturn = true;
        Assert.True(await service.StartAsync(_spec.Tasks[1]));
        Assert.Equal("T3", service.Active!.TaskId);
    }

    [Fact]
    public async Task ATaskWithNoFiles_OpensTheProjectWindow()
    {
        var service = Create();
        await service.Loaded;

        await service.StartAsync(_spec.Tasks[1]);

        Assert.Empty(_documents.Opened);
        Assert.EndsWith("ExplorerViewModel", ((FakeNavigationService)_host.Get<INavigationService>()).LastPageKey);
    }

    private sealed class OpenedFiles : IWorkbenchDocuments
    {
        public List<string> Opened { get; } = [];

        public void OpenToolPage(Type pageViewModel, object? parameter = null)
        {
        }

        public void OpenFile(string filePath, LspPosition? position = null) => Opened.Add(filePath);

        public void SelectStep()
        {
        }
    }
}

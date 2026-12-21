using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T21 (R9.1, R9.3, R9.5): the task bar, the Edit code by hand command and the chip.
public sealed class ManualTaskBarTests : IDisposable
{
    private readonly PresentationHost _host = new();
    private readonly FakeFlowSpecSource _spec = new();
    private readonly string _project;
    private readonly ManualTaskService _service;
    private readonly ManualTaskBarViewModel _bar;

    public ManualTaskBarTests()
    {
        _project = _host.MakeProject("src/A.cs");
        File.SetLastWriteTimeUtc(Path.Combine(_project, "src", "A.cs"), DateTime.UtcNow.AddHours(-1));
        _spec.SpecFolderPath = Directory.CreateDirectory(Path.Combine(_project, "specs", "demo")).FullName;
        _spec.Tasks.Add(new BuildTask("T2", "Rename `src/A.cs`", ["R1.2"]));
        _host.Get<IWorkingDirectoryContext>().SetCurrent(_project);
        _service = new ManualTaskService(
            _host.Get<IWorkingDirectoryContext>(), _host.Get<IWorkModeService>(), _host.Get<IWorkingTreeSnapshot>(),
            _host.Get<ITraceStore>(), _spec, _host.Dialogs, _host.Settings, _host.Get<AgentSessions>());
        _bar = new ManualTaskBarViewModel(_service, _host.Get<IWorkModeService>(), _host.Get<AgentSessions>());
    }

    public void Dispose() => _host.Dispose();

    [Fact]
    public void EditByHand_IsOnlyOffered_ForAnOpenTaskOfAnApprovedList()
    {
        Assert.True(_bar.EditByHandCommand.CanExecute("T2"));
        Assert.False(_bar.EditByHandCommand.CanExecute("T9"));
        Assert.False(_bar.EditByHandCommand.CanExecute(null));

        _spec.CanBuild = false;
        Assert.False(_bar.EditByHandCommand.CanExecute("T2"));
    }

    [Fact]
    public async Task Start_ShowsTheBarInCodeMode_WithTheTaskChip_AndStopClearsBoth()
    {
        await _service.Loaded;
        await _bar.EditByHandCommand.ExecuteAsync("T2");

        Assert.True(_bar.IsVisible);
        Assert.Equal("Working on T2: Rename `src/A.cs`", _bar.Title);
        var chips = _host.Get<AgentSessions>().Code.Prompt.Context!.Chips;
        var chip = Assert.Single(chips, c => c.Kind == PromptContextKind.Task);
        Assert.Contains("R1.2", chip.Context);

        // R9.3: Back to spec hides the bar but keeps the task.
        _bar.BackToSpecCommand.Execute(null);
        Assert.False(_bar.IsVisible);
        Assert.True(_bar.HasTask);

        await _bar.StopCommand.ExecuteAsync(null);
        Assert.False(_bar.HasTask);
        Assert.DoesNotContain(chips, c => c.Kind == PromptContextKind.Task);
    }

    [Fact]
    public async Task ChangedCount_FollowsTheFilesChangedSinceTheStart()
    {
        await _service.Loaded;
        await _bar.EditByHandCommand.ExecuteAsync("T2");
        Assert.Equal(0, _bar.ChangedCount);
        Assert.Equal("No files changed yet", _bar.ChangedCountText);

        File.WriteAllText(Path.Combine(_project, "src", "A.cs"), "changed\n");
        _bar.RefreshCount();

        Assert.Equal(1, _bar.ChangedCount);
        Assert.Equal("1 file changed", _bar.ChangedCountText);
    }

    // T23 (NFR-5): no "file(s)".
    [Theory]
    [InlineData(0, "No files changed yet")]
    [InlineData(1, "1 file changed")]
    [InlineData(3, "3 files changed")]
    public void ChangedCountFor_UsesTheRightNoun(int count, string expected) =>
        Assert.Equal(expected, ManualTaskBarViewModel.ChangedCountFor(count));

    [Fact]
    public void Toolbar_ShowsTheBadge_WhileATaskIsActive()
    {
        var service = _host.Get<ManualTaskService>();
        var toolbar = _host.Get<MainToolbarViewModel>();
        Assert.False(toolbar.HasManualTask);

        service.Active = new ManualTask(_spec.SpecFolderPath, "T2", "Rename", [], DateTimeOffset.UtcNow, "time:0");

        Assert.True(toolbar.HasManualTask);
    }
}

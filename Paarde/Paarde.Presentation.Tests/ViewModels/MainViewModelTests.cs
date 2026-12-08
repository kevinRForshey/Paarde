using Paarde.Presentation.ViewModels.Flow;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.ViewModels;

// The guided flow's Project step: open or start a project, recent projects, and "Continue →".
public class MainViewModelTests : IDisposable
{
    private readonly FakeRunSessionStore _runSessionStore = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeFolderPickerService _folderPicker = new();
    private readonly FakeGitService _git = new();
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "paarde-main-" + Guid.NewGuid().ToString("N"));

    public MainViewModelTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private (MainViewModel Sut, FlowCoordinator Coordinator, PromptViewModel Prompt) CreateSut()
    {
        var prompt = new PromptViewModel(new FakeLlmRunner(), _settings, new FakeFolderPickerService(), new FakeFilePickerService(), new FakePromptResultStore(), new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), _workingDirectory, new FakeUiDispatcher());
        var coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        return (new MainViewModel(_runSessionStore, _settings, prompt, coordinator, _folderPicker, _git, new HowItWorksViewModel(_settings)), coordinator, prompt);
    }

    private static RunSession CreateSession(string workingDirectoryPath) => new(
        Guid.NewGuid().ToString("N"),
        DateTimeOffset.UtcNow,
        workingDirectoryPath,
        "composed prompt",
        "raw output",
        "tutorial text",
        Array.Empty<RunSessionFile>(),
        Array.Empty<ApplyHistoryEntry>(),
        "prompt");

    [Fact]
    public void WithoutAProject_PrimaryOpensAProject()
    {
        var (sut, _, _) = CreateSut();

        sut.OnNavigatedTo(null!);

        Assert.False(sut.HasProject);
        Assert.Equal("Open a project…", sut.FlowPrimaryLabel);
        Assert.Same(sut.OpenExistingCommand, sut.FlowPrimaryCommand);
        Assert.False(sut.FlowPrimaryPulse);
    }

    [Fact]
    public async Task OpenExisting_SetsTheProjectAndPulsesContinue()
    {
        var (sut, coordinator, _) = CreateSut();
        _folderPicker.FolderToReturn = _temp;

        await sut.OpenExistingCommand.ExecuteAsync(null);

        Assert.True(sut.HasProject);
        Assert.Equal(_temp, coordinator.WorkingDirectoryPath);
        Assert.Equal(Path.GetFileName(_temp), sut.ProjectName);
        Assert.Equal("Continue →", sut.FlowPrimaryLabel);
        Assert.True(sut.FlowPrimaryPulse);
        Assert.Equal(_temp, await _settings.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory));
    }

    [Fact]
    public async Task Continue_GoesToTheSpecStep()
    {
        var (sut, coordinator, _) = CreateSut();
        await sut.OpenRecentProjectCommand.ExecuteAsync(_temp);

        sut.ContinueCommand.Execute(null);

        Assert.Equal(FlowStep.Spec, coordinator.CurrentStep);
    }

    [Fact]
    public void RecentProjects_ListsExistingSessionFoldersOnlyOnce()
    {
        _runSessionStore.SessionsToList = new[]
        {
            CreateSession(_temp),
            CreateSession(_temp),
            CreateSession(Path.Combine(_temp, "does-not-exist")),
        };
        var (sut, _, _) = CreateSut();

        sut.OnNavigatedTo(null!);

        Assert.Equal(new[] { _temp }, sut.RecentProjects);
        Assert.True(sut.HasRecentProjects);
    }

    [Fact]
    public async Task CreateProject_MakesTheFolderSpecsAndGitThenOpensIt()
    {
        var (sut, coordinator, _) = CreateSut();
        sut.ToggleNewProjectCommand.Execute(null);
        Assert.Equal("Create project", sut.FlowPrimaryLabel);

        sut.NewProjectParent = _temp;
        sut.NewProjectName = "demo";
        await sut.CreateProjectCommand.ExecuteAsync(null);

        var path = Path.Combine(_temp, "demo");
        Assert.True(Directory.Exists(Path.Combine(path, "specs")));
        Assert.Contains("init", _git.Calls);
        Assert.Equal(path, coordinator.WorkingDirectoryPath);
        Assert.False(sut.ShowNewProjectForm);
        Assert.Equal(string.Empty, sut.ErrorMessage);
    }

    [Fact]
    public async Task CreateProject_RefusesANonEmptyFolder()
    {
        var (sut, coordinator, _) = CreateSut();
        Directory.CreateDirectory(Path.Combine(_temp, "taken"));
        File.WriteAllText(Path.Combine(_temp, "taken", "x.txt"), "x");
        sut.NewProjectParent = _temp;
        sut.NewProjectName = "taken";

        await sut.CreateProjectCommand.ExecuteAsync(null);

        Assert.Contains("isn't empty", sut.ErrorMessage);
        Assert.Equal(string.Empty, coordinator.WorkingDirectoryPath);
    }
}

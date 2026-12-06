using Paarde.Core.Flow;
using Paarde.Core.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// The guided flow's Spec step (describe → draft, or pick → checklist → Build), the open spec's
// read-only flow views (SpecTodoViewModel.Flow) and the full editor's flow footer (SpecEditorFlowPage).
public class SpecStepViewModelTests : IDisposable
{
    private const string Spec =
        "# Demo\n" +
        "\n" +
        "## Tasks\n" +
        "\n" +
        "- [x] Parse the CSV\n" +
        "- [ ] Write the JSON\n" +
        "  - [ ] Pick columns\n" +
        "  - [x] Pretty print\n" +
        "- [ ] Add a --help flag\n";

    private readonly FakeLlmRunner _llm = new() { ResultToReturn = new() { Success = true, Output = "Here's the spec." } };
    private readonly FakePromptResultStore _results = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeDialogService _dialog = new();
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeSpecStep_").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string WriteSpec(string name = "demo", string text = Spec)
    {
        var path = Path.Combine(_root, "specs", name, "tasks.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private sealed record Harness(SpecStepViewModel Sut, FlowCoordinator Coordinator, SpecTodoViewModel Spec, PromptViewModel Prompt, BuildStepViewModel Build);

    private async Task<Harness> CreateAsync(bool workingDirectory = true)
    {
        if (workingDirectory)
        {
            await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, _root);
        }

        var prompt = new PromptViewModel(_llm, _settings, new FakeFolderPickerService(), new FakeFilePickerService(), _results, new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), _workingDirectory, new FakeUiDispatcher());
        var tutorial = new TutorialViewModel(_results, new FakeApplyOrchestrationService(), new FakeApplyHistoryLog(), _dialog, _llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner());
        var spec = new SpecTodoViewModel(new FakeSpecFileService(), () => new FakeSpecFileWatcher(), _settings, _workingDirectory, new FakeFilePickerService(), new FakeFolderPickerService(), _dialog, _navigation, new FakeUiDispatcher());
        var coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        var build = new BuildStepViewModel(coordinator, prompt, tutorial, spec, _results);
        var sut = new SpecStepViewModel(coordinator, spec, prompt, _results, build);
        if (workingDirectory)
        {
            _workingDirectory.SetCurrent(_root);
        }

        return new Harness(sut, coordinator, spec, prompt, build);
    }

    [Fact]
    public async Task WithNoSpecs_AsksForADescription()
    {
        var h = await CreateAsync();

        await h.Sut.RefreshAsync();

        Assert.False(h.Sut.HasSpecs);
        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.ShowPicker);
        Assert.False(h.Sut.ShowChecklist);
        Assert.Equal("Draft spec with the agent", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Describe the feature you want to build.", h.Sut.FlowInstruction);
        Assert.False(h.Sut.DraftSpecCommand.CanExecute(null));

        h.Sut.FeatureDescription = "A CSV to JSON converter";

        Assert.True(h.Sut.DraftSpecCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnExistingSpec_OpensWithItsChecklistAndBuildsTheOpenItems()
    {
        var path = WriteSpec();
        var h = await CreateAsync();

        await h.Sut.RefreshAsync();

        Assert.True(h.Sut.ShowPicker);
        Assert.True(h.Sut.ShowChecklist);
        Assert.Equal(path, h.Sut.SelectedSpec?.FullPath);
        Assert.Equal("demo", h.Sut.SelectedSpec?.DisplayPath);
        Assert.Equal("2 of 5 done", h.Sut.ProgressText);
        Assert.Equal("Build 2 items →", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal("Check the plan for demo.", h.Sut.FlowInstruction);
        Assert.Contains(h.Sut.Checklist, r => r.Title == "Tasks" && r.IsHeading);
        Assert.Contains(h.Sut.Checklist, r => r.Title == "Pick columns" && r.Depth == 1 && r.IsTask && !r.IsDone);
        Assert.DoesNotContain(h.Sut.Checklist, r => r.IsHighlighted);

        h.Sut.BuildCommand.Execute(null);

        Assert.Equal(FlowStep.Implement, h.Coordinator.CurrentStep);
        Assert.Equal("Build 2 items from demo", h.Build.SummaryTitle);
        Assert.Contains("Pick columns", h.Prompt.PromptText);
    }

    [Fact]
    public async Task FlowViews_OfTheOpenSpec()
    {
        WriteSpec();
        var h = await CreateAsync();
        Assert.Null(h.Spec.OpenSpecDisplayName);
        Assert.Empty(h.Spec.GetChecklist());
        Assert.Empty(h.Spec.GetOpenItemTitles());

        await h.Sut.RefreshAsync();

        Assert.Equal("demo", h.Spec.OpenSpecDisplayName);
        Assert.Equal(new[] { "Pick columns", "Add a --help flag" }, h.Spec.GetOpenItemTitles());
        Assert.Equal(new[] { "Parse the CSV", "Pretty print" }, h.Spec.GetDoneItemTitles());
        Assert.Equal(2, h.Spec.GetChecklist(highlightOpen: true).Count(r => r.IsHighlighted));
        Assert.True(await h.Spec.OpenSpecFileAsync(h.Spec.OpenSpecPath!));
    }

    [Fact]
    public async Task AnotherFileName_IsShownByName()
    {
        var path = Path.Combine(_root, "ROADMAP.md");
        File.WriteAllText(path, "# Roadmap\n\n- [ ] Ship it\n");
        var h = await CreateAsync();

        Assert.True(await h.Spec.OpenSpecFileAsync(path));

        Assert.Equal("ROADMAP", h.Spec.OpenSpecDisplayName);
    }

    [Fact]
    public async Task PickingAnotherSpec_OpensIt()
    {
        WriteSpec();
        var other = WriteSpec("other", "# Other\n\n- [ ] One\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.SelectedSpec = h.Sut.Specs.Single(s => s.FullPath == other);
        await h.Spec.LastOperation;
        await Task.Delay(50);

        Assert.Equal(other, h.Spec.OpenSpecPath);
        Assert.Equal("0 of 1 done", h.Sut.ProgressText);
        Assert.Equal("Build 1 item →", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task ASpecWithNothingOpen_OffersTest()
    {
        WriteSpec(text: "# Demo\n\n- [x] Done already\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        Assert.Equal("Test it →", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Every item in demo is done.", h.Sut.FlowInstruction);

        h.Sut.GoToTestCommand.Execute(null);

        Assert.Equal(FlowStep.Test, h.Coordinator.CurrentStep);
    }

    [Fact]
    public async Task NewSpecThenCancel_ReturnsToTheChecklist()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.NewSpecCommand.Execute(null);

        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.ShowPicker);
        Assert.Equal("Describe the new feature.", h.Sut.FlowInstruction);

        h.Sut.CancelNewSpecCommand.Execute(null);

        Assert.False(h.Sut.ShowDescribe);
        Assert.True(h.Sut.ShowChecklist);
    }

    [Fact]
    public async Task WriteItMyself_CreatesABlankSpecAndOpensTheEditor()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "Add a login page";

        await h.Sut.WriteSpecMyselfCommand.ExecuteAsync(null);

        var path = Path.Combine(_root, "specs", "add-a-login-page", "tasks.md");
        Assert.True(File.Exists(path));
        Assert.StartsWith("# Add a login page", File.ReadAllText(path));
        Assert.Equal(path, h.Spec.OpenSpecPath);
        Assert.False(h.Sut.ShowDescribe);
        Assert.Equal(string.Empty, h.Sut.FeatureDescription);
        Assert.Equal(typeof(SpecTodoViewModel).FullName, _navigation.LastPageKey);
    }

    [Fact]
    public async Task DraftSpec_WritesTheAgentsSpecAndPulsesBuild()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        _results.OnSetResult = () =>
        {
            if (_results.Tutorial.Length > 0 && _results.Files.Count == 0)
            {
                _results.Files.Add(new ProposedFileChangeViewModel("specs/csv-to-json/tasks.md", "# CSV to JSON\n\n## Tasks\n\n- [ ] Read the file\n"));
            }
        };
        h.Sut.FeatureDescription = "CSV to JSON";

        await h.Sut.DraftSpecCommand.ExecuteAsync(null);

        var path = Path.Combine(_root, "specs", "csv-to-json", "tasks.md");
        Assert.Equal(string.Empty, h.Sut.DraftError);
        Assert.True(File.Exists(path));
        Assert.Contains("CSV to JSON", _llm.LastPrompt);
        Assert.Equal(path, h.Spec.OpenSpecPath);
        Assert.False(h.Sut.IsDrafting);
        Assert.True(h.Sut.FlowPrimaryPulse);
        Assert.Equal("Here's the plan for csv-to-json. Does it look right?", h.Sut.FlowInstruction);
        Assert.Empty(_results.Files);
        Assert.Equal(string.Empty, h.Prompt.PromptText);
    }

    [Fact]
    public async Task DraftSpec_WithoutASpecFromTheAgent_ShowsAnError()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "CSV to JSON";

        await h.Sut.DraftSpecCommand.ExecuteAsync(null);

        Assert.Contains("didn't write a spec", h.Sut.DraftError);
        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.IsDrafting);
    }

    [Fact]
    public async Task Rework_HighlightsTheOpenItems()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Coordinator.ReworkSpec("tests failed");
        await h.Sut.RefreshAsync();

        Assert.True(h.Sut.IsReworking);
        Assert.Equal(2, h.Sut.Checklist.Count(r => r.IsHighlighted));
        Assert.Equal("Update the spec, then build again.", h.Sut.FlowInstruction);
    }

    [Fact]
    public async Task EditSpec_OpensTheFullEditorInsideTheSpecStep()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.EditSpecCommand.Execute(null);

        Assert.Equal(typeof(SpecTodoViewModel).FullName, _navigation.LastPageKey);
        Assert.Equal(FlowStep.Spec, h.Coordinator.CurrentStep);
    }

    [Fact]
    public async Task WithoutAProject_NothingCanBeDrafted()
    {
        var h = await CreateAsync(workingDirectory: false);
        h.Sut.OnNavigatedTo(null!);
        h.Sut.FeatureDescription = "Something";

        Assert.False(h.Sut.DraftSpecCommand.CanExecute(null));
        Assert.False(h.Sut.WriteSpecMyselfCommand.CanExecute(null));
        h.Sut.CancelDraftCommand.Execute(null);
        h.Sut.OnNavigatedFrom();
    }

    [Fact]
    public async Task EditorFlowPage_DoneEditingOrSaveAndGoBack()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        var factory = new FlowPageAdapterFactory(new EmptyServiceProvider());
        factory.Initialize(h.Coordinator);

        var page = factory.Create(h.Spec, h.Coordinator)!;

        Assert.Same(page, factory.Create(h.Spec, h.Coordinator));
        Assert.Null(factory.Create(new object(), h.Coordinator));
        Assert.Equal(FlowStep.Spec, page.FlowStep);
        Assert.Equal("Done editing →", page.FlowPrimaryLabel);
        Assert.Equal("← Back to the checklist", page.FlowBackLabel);

        h.Spec.ToggleCheckedCommand.Execute(h.Spec.RootItems.SelectMany(r => r.SelfAndDescendants()).First(r => r.Title == "Add a --help flag"));

        Assert.Equal("Save and go back", page.FlowPrimaryLabel);

        h.Coordinator.GoTo(FlowStep.Spec);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.False(h.Spec.HasPendingChanges);
        Assert.Contains("- [x] Add a --help flag", File.ReadAllText(h.Spec.OpenSpecPath!));
        Assert.Equal("Done editing →", page.FlowPrimaryLabel);

        page.FlowBackCommand!.Execute(null);

        Assert.Equal(FlowStep.Spec, h.Coordinator.CurrentStep);
        Assert.Equal(FlowEntryReason.Back, h.Coordinator.LastEntryReason);
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}

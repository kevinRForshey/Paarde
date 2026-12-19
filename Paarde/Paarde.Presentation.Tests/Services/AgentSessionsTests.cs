using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Services;

// specs/code-mode T4 (R5.8, R5.9, AC-8): the two agent sessions, built from the real service graph so
// a leak through a shared singleton would show up here.
public sealed class AgentSessionsTests : IDisposable
{
    private readonly string _appData = Path.Combine(Path.GetTempPath(), "paarde-sessions-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeLlmRunner _runner = new();
    private readonly FakeReviewPolicyProvider _policy = new();
    private readonly ServiceProvider _provider;

    public AgentSessionsTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<LocalSettingsOptions>(o => o.ApplicationDataFolder = _appData);

        // What a host registers itself.
        services.AddSingleton<INavigationService, FakeNavigationService>();
        services.AddSingleton<IDialogService, FakeDialogService>();
        services.AddSingleton<IUiDispatcher, FakeUiDispatcher>();
        services.AddSingleton<IFolderPickerService, FakeFolderPickerService>();
        services.AddSingleton<IFilePickerService, FakeFilePickerService>();
        services.AddSingleton<IFileSavePickerService, FakeFileSavePickerService>();
        services.AddSingleton<IThemeSelectorService, FakeThemeSelectorService>();
        services.AddSingleton<IWindowAppearanceService, FakeWindowAppearanceService>();

        services.AddPaardePresentation();

        // Later registrations win: settings that load synchronously, and an agent that answers at once.
        services.AddSingleton<ILocalSettingsService>(_settings);
        services.AddSingleton<ILlmRunner>(_runner);
        services.AddSingleton<IReviewPolicyProvider>(_policy);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false });
    }

    public void Dispose()
    {
        _provider.Dispose();
        if (Directory.Exists(_appData))
        {
            Directory.Delete(_appData, recursive: true);
        }
    }

    private AgentSessions Sessions => _provider.GetRequiredService<AgentSessions>();

    [Fact]
    public void SpecSession_IsTheExistingSingletons()
    {
        var spec = Sessions.Spec;

        Assert.Equal(WorkMode.Spec, spec.Mode);
        Assert.Same(_provider.GetRequiredService<PromptViewModel>(), spec.Prompt);
        Assert.Same(_provider.GetRequiredService<TutorialViewModel>(), spec.Review);
        Assert.Same(_provider.GetRequiredService<CodeReviewViewModel>(), spec.CodeReview);
        Assert.Same(_provider.GetRequiredService<IPromptResultStore>(), spec.Results);
    }

    [Fact]
    public void CodeSession_HasItsOwnPromptReviewAndStore()
    {
        var sessions = Sessions;

        Assert.Same(sessions, _provider.GetRequiredService<AgentSessions>());
        Assert.Equal(WorkMode.Code, sessions.Code.Mode);
        Assert.NotSame(sessions.Spec.Prompt, sessions.Code.Prompt);
        Assert.NotSame(sessions.Spec.Review, sessions.Code.Review);
        Assert.NotSame(sessions.Spec.CodeReview, sessions.Code.CodeReview);
        Assert.NotSame(sessions.Spec.Results, sessions.Code.Results);
    }

    [Fact]
    public void Active_FollowsTheWorkMode()
    {
        var sessions = Sessions;
        var mode = _provider.GetRequiredService<IWorkModeService>();
        var changes = new List<string?>();
        sessions.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        Assert.Same(sessions.Spec, sessions.Active);

        mode.Set(WorkMode.Code);
        Assert.Same(sessions.Code, sessions.Active);
        Assert.Contains(nameof(AgentSessions.Active), changes);

        mode.Set(WorkMode.Spec);
        Assert.Same(sessions.Spec, sessions.Active);
        Assert.Same(sessions.Code, sessions.For(WorkMode.Code));
        Assert.Same(sessions.Spec, sessions.For(WorkMode.Spec));
    }

    // R5.9 / AC-8: a Code-mode result never reaches the Spec session (and so the Build review).
    [Fact]
    public void CodeResult_DoesNotReachTheSpecSession()
    {
        var sessions = Sessions;

        sessions.Code.Results.SetResult("Renames Main.", [new ProposedFileChangeViewModel("Program.cs", "class P {}")], _appData);

        Assert.Single(sessions.Code.Review.Files);
        Assert.Equal("Renames Main.", sessions.Code.Review.Tutorial);
        Assert.Empty(sessions.Spec.Results.Files);
        Assert.Equal(string.Empty, sessions.Spec.Results.Tutorial);
        Assert.Empty(sessions.Spec.Review.Files);
        Assert.Equal(string.Empty, sessions.Spec.Review.Tutorial);
    }

    // R5.9: and a Spec-mode result doesn't show in Code mode's review either.
    [Fact]
    public void SpecResult_DoesNotReachTheCodeSession()
    {
        var sessions = Sessions;

        sessions.Spec.Results.SetResult("Builds T6.", [new ProposedFileChangeViewModel("Spec.cs", "class S {}")], _appData);

        Assert.Single(sessions.Spec.Review.Files);
        Assert.Empty(sessions.Code.Results.Files);
        Assert.Equal(string.Empty, sessions.Code.Results.Tutorial);
        Assert.Empty(sessions.Code.Review.Files);
        Assert.Equal(string.Empty, sessions.Code.Review.Tutorial);
    }

    // specs/code-mode T12 (R5.1, R5.2): the Code prompt sends the focused file and selection; the Spec
    // prompt has no chips and sends only what was typed.
    [Fact]
    public async Task CodeRun_SendsTheFileAndSelection_SpecRunDoesNot()
    {
        var sessions = Sessions;
        var editor = _provider.GetRequiredService<IActiveEditorContext>();
        var folder = Path.Combine(_appData, "project");
        Directory.CreateDirectory(folder);
        _provider.GetRequiredService<IWorkingDirectoryContext>().SetCurrent(folder);
        editor.SetActiveDocument(Path.Combine(folder, "Program.cs"), null);
        editor.SetSelection(new EditorSelection(3, 4, "void Main() {}"));
        _runner.ResultToReturn = new LlmRunResult { Success = true, Output = """{"responseType": "development", "tutorial": "ok", "files": []}""" };

        sessions.Code.Prompt.PromptText = "Rename this method to Run";
        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);
        var codePrompt = _runner.LastPrompt!;

        sessions.Spec.Prompt.PromptText = "Rename this method to Run";
        await sessions.Spec.Prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.Contains("The file open in the editor is Program.cs.", codePrompt);
        Assert.Contains("void Main() {}", codePrompt);
        Assert.Null(sessions.Spec.Prompt.Context);
        Assert.DoesNotContain("Program.cs", _runner.LastPrompt!);
    }

    // A real run through the Code session's prompt lands in its own store only.
    [Fact]
    public async Task CodeRun_LandsInTheCodeStoreOnly()
    {
        var sessions = Sessions;
        _runner.ResultToReturn = new LlmRunResult
        {
            Success = true,
            Output = """{"responseType": "development", "tutorial": "Adds Foo.", "files": [{ "path": "Foo.cs", "content": "class Foo {}", "steps": [] }]}""",
        };
        sessions.Code.Prompt.PromptText = "Add a Foo class";

        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.Equal("Foo.cs", Assert.Single(sessions.Code.Results.Files).FilePath);
        Assert.Single(sessions.Code.Review.Files);
        Assert.Empty(sessions.Spec.Results.Files);
        Assert.Empty(sessions.Spec.Review.Files);
    }

    [Fact]
    public async Task CodePrompt_SavesItsTextAndAttachmentsUnderItsOwnKeys()
    {
        var sessions = Sessions;

        sessions.Code.Prompt.PromptText = "rename this";
        await sessions.Code.Prompt.SavePromptCommand.ExecuteAsync(null);
        sessions.Code.Prompt.AttachMentionedFile("Program.cs");

        Assert.True(_settings.Contains("Code.SavedPrompt"));
        Assert.True(_settings.Contains("Code.SavedContextPaths"));
        Assert.False(_settings.Contains("SavedPrompt"));
        Assert.False(_settings.Contains("SavedContextPaths"));
        Assert.Equal(string.Empty, sessions.Spec.Prompt.PromptText);
        Assert.Empty(sessions.Spec.Prompt.AttachedPaths);
    }

    // Design §4: the Code prompt follows the project the flow opened and never sets it.
    [Fact]
    public void CodePrompt_FollowsTheWorkingDirectoryWithoutSettingIt()
    {
        var sessions = Sessions;
        var context = _provider.GetRequiredService<IWorkingDirectoryContext>();
        var folderA = Path.Combine(_appData, "a");
        var folderB = Path.Combine(_appData, "b");

        context.SetCurrent(folderA);
        Assert.Equal(folderA, sessions.Code.Prompt.WorkingDirectoryPath);

        sessions.Spec.Prompt.WorkingDirectoryPath = folderB;
        Assert.Equal(folderB, sessions.Code.Prompt.WorkingDirectoryPath);

        sessions.Code.Prompt.WorkingDirectoryPath = Path.Combine(_appData, "c");
        Assert.Equal(folderB, context.CurrentPath);
        Assert.Equal(folderB, sessions.Spec.Prompt.WorkingDirectoryPath);
    }

    // specs/code-mode T5 (R5.10): the follows-active store.
    [Fact]
    public void ActiveResults_ForwardTheActiveStoreOnly()
    {
        var sessions = Sessions;
        var active = _provider.GetRequiredService<IActivePromptResults>();
        var mode = _provider.GetRequiredService<IWorkModeService>();
        var switched = 0;
        active.Switched += (_, _) => switched++;

        sessions.Spec.Results.SetResult("Spec run.", [new ProposedFileChangeViewModel("Spec.cs", "s")], _appData);
        Assert.Equal("Spec.cs", Assert.Single(active.Files).FilePath);
        Assert.Equal("Spec run.", active.Tutorial);

        // A Code result while in Spec mode changes nothing here.
        sessions.Code.Results.SetResult("Code run.", [new ProposedFileChangeViewModel("Code.cs", "c")], _appData);
        Assert.Equal("Spec.cs", Assert.Single(active.Files).FilePath);

        mode.Set(WorkMode.Code);
        Assert.Equal(1, switched);
        Assert.Same(sessions.Code.Results, active.Store);
        Assert.Equal("Code.cs", Assert.Single(active.Files).FilePath);
        Assert.Equal("Code run.", active.Tutorial);

        mode.Set(WorkMode.Spec);
        Assert.Equal(2, switched);
        Assert.Equal("Spec.cs", Assert.Single(active.Files).FilePath);
    }

    [Fact]
    public void ExplorerTree_MarksTheActiveModesFiles()
    {
        var sessions = Sessions;
        var mode = _provider.GetRequiredService<IWorkModeService>();
        var folder = Path.Combine(_appData, "proj");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Spec.cs"), "s");
        File.WriteAllText(Path.Combine(folder, "Code.cs"), "c");
        var tree = _provider.GetRequiredService<ExplorerTreeViewModel>();
        sessions.Spec.Results.SetResult("Spec run.", [new ProposedFileChangeViewModel("Spec.cs", "s2")], folder);
        sessions.Code.Results.SetResult("Code run.", [new ProposedFileChangeViewModel("Code.cs", "c2")], folder);
        _provider.GetRequiredService<IWorkingDirectoryContext>().SetCurrent(folder);

        bool Touched(string name) => tree.Nodes.Single(n => n.Name == name).IsTouched;
        Assert.True(Touched("Spec.cs"));
        Assert.False(Touched("Code.cs"));

        mode.Set(WorkMode.Code);
        Assert.False(Touched("Spec.cs"));
        Assert.True(Touched("Code.cs"));
    }

    [Fact]
    public void OpenFiles_ResolvesWithBothSessions()
    {
        Assert.NotNull(_provider.GetRequiredService<OpenFilesViewModel>());
        Assert.Same(_provider.GetRequiredService<IActivePromptResults>(), _provider.GetRequiredService<IActivePromptResults>());
    }

    // specs/code-mode T13 (R5.8): the Agent panel shows the active mode's session.
    [Fact]
    public void AgentPanel_FollowsTheActiveSession()
    {
        var sessions = Sessions;
        var panel = _provider.GetRequiredService<AssistantPanelViewModel>();
        var mode = _provider.GetRequiredService<IWorkModeService>();
        var changed = new List<string?>();
        panel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Same(sessions.Spec.Prompt, panel.Compose);
        Assert.Null(panel.Context);

        mode.Set(WorkMode.Code);

        Assert.Same(sessions.Code.Prompt, panel.Compose);
        Assert.Same(sessions.Code.Review, panel.Review);
        Assert.NotNull(panel.Context);
        Assert.Contains(nameof(AssistantPanelViewModel.Compose), changed);
        Assert.Contains(nameof(AssistantPanelViewModel.Review), changed);

        mode.Set(WorkMode.Spec);
        Assert.Same(sessions.Spec.Review, panel.Review);
    }

    // specs/code-mode T13 (R5.8): a run finishing in the other mode's session doesn't flip the tab.
    [Fact]
    public async Task AgentPanel_FlipsToReview_OnlyForTheActiveSession()
    {
        var sessions = Sessions;
        var panel = _provider.GetRequiredService<AssistantPanelViewModel>();
        _provider.GetRequiredService<IWorkModeService>().Set(WorkMode.Code);
        _runner.ResultToReturn = new LlmRunResult { Success = true, Output = """{"responseType": "development", "tutorial": "Done.", "files": []}""" };

        sessions.Spec.Prompt.PromptText = "Spec work";
        await sessions.Spec.Prompt.RunPromptCommand.ExecuteAsync(null);
        Assert.Equal(0, panel.SelectedTabIndex);

        sessions.Code.Prompt.PromptText = "Code work";
        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);
        Assert.Equal(1, panel.SelectedTabIndex);
    }

    // specs/code-mode T14, AC-5 (R5.4-R5.6): with review Required, a Code-mode proposal can't be
    // applied until its file is ticked. The apply writes the file and adds nothing to a spec's trace.
    [Fact]
    public async Task CodeApply_IsGatedByReview_AndLeavesNoTrace()
    {
        var sessions = Sessions;
        var folder = Path.Combine(_appData, "project");
        Directory.CreateDirectory(folder);
        _provider.GetRequiredService<IWorkingDirectoryContext>().SetCurrent(folder);
        var traceChanges = 0;
        _provider.GetRequiredService<ITraceStore>().Changed += (_, _) => traceChanges++;
        _policy.Set(ReviewMode.Required);
        _runner.ResultToReturn = new LlmRunResult
        {
            Success = true,
            Output = """{"responseType": "development", "tutorial": "Adds Foo.", "files": [{ "path": "Foo.cs", "content": "class Foo {}", "steps": [] }]}""",
        };
        sessions.Code.Prompt.PromptText = "Add a Foo class";
        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);

        var review = sessions.Code.CodeReview;
        Assert.True(review.IsEnforced);
        Assert.False(sessions.Code.Review.ApplySelectedCommand.CanExecute(null));

        review.Items.Single().IsReviewed = true;
        Assert.True(sessions.Code.Review.ApplySelectedCommand.CanExecute(null));
        await sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null);

        Assert.Equal("class Foo {}", File.ReadAllText(Path.Combine(folder, "Foo.cs")));
        Assert.Equal(0, traceChanges);
        Assert.False(Directory.EnumerateFiles(folder, "trace.json", SearchOption.AllDirectories).Any());
    }

    // specs/code-mode T15 (R5.7): a Code-mode run goes into History marked as one.
    [Fact]
    public async Task CodeRun_IsInHistory_WithTheCodeChip()
    {
        var sessions = Sessions;
        _runner.ResultToReturn = new LlmRunResult { Success = true, Output = """{"responseType": "development", "tutorial": "ok", "files": []}""" };
        sessions.Code.Prompt.PromptText = "Tidy Program.cs";

        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);

        var run = Assert.Single(_provider.GetRequiredService<IRunSessionStore>().ListSessions());
        Assert.Equal(WorkMode.Code, run.Mode);
        Assert.True(HistorySessionRow.From(run).IsCodeMode);
    }
}

using Paarde.Core.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.ViewModels;

// specs/passenger-style-shell T20: the file tree the Project tool window and the Explorer page share.
public class ExplorerTreeViewModelTests : IDisposable
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakePromptResultStore _promptResultStore = new();
    private readonly FakeFolderPickerService _folderPicker = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly string _folder;

    public ExplorerTreeViewModelTests()
    {
        _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeTests_").FullName, "todo-cli");
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        File.WriteAllText(Path.Combine(_folder, "README.md"), "# todo");
        File.WriteAllText(Path.Combine(_folder, "src", "Program.cs"), "// todo");
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private ExplorerTreeViewModel CreateSut() => new(_settings, _promptResultStore, _folderPicker, _workingDirectory);

    private ExplorerViewModel CreateExplorer(ExplorerTreeViewModel tree)
    {
        var llm = new FakeLlmRunner();
        var dialogs = new FakeDialogService();
        var compose = new PromptViewModel(llm, _settings, _folderPicker, new FakeFilePickerService(), _promptResultStore, new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), new FakeWorkingDirectoryContext(), new FakeUiDispatcher());
        var review = new TutorialViewModel(_promptResultStore, new FakeApplyOrchestrationService(), new FakeApplyHistoryLog(), dialogs, llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        var assistant = new AssistantPanelViewModel(compose, review, _promptResultStore);

        return new ExplorerViewModel(_settings, _promptResultStore, llm, new FakeFileChangeApplyService(), dialogs, new FakeLanguageServerSessionManager(), _folderPicker, assistant, new FakeUiDispatcher(), tree: tree);
    }

    [Fact]
    public async Task LoadAsync_ShowsTheSavedFolder_NamedByItsFolderName()
    {
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, _folder);
        var sut = CreateSut();

        await sut.LoadAsync();

        Assert.Equal("todo-cli", sut.ProjectName);
        Assert.False(sut.HasNoProject);
        Assert.Equal(["src", "README.md"], sut.Root!.Children.Select(c => c.Name));
    }

    // Opening a file from the tool window loads the Explorer page, which loads the tree again: the
    // same folder must keep the tree (and its selection) as it is.
    [Fact]
    public async Task LoadAsync_ForTheFolderAlreadyShown_KeepsTheTree()
    {
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, _folder);
        var sut = CreateSut();
        await sut.LoadAsync();
        var root = sut.Root;
        sut.SelectedNode = root!.Children[1];

        await sut.LoadAsync();

        Assert.Same(root, sut.Root);
        Assert.Same(root.Children[1], sut.SelectedNode);
    }

    // The tree is made lazily, so the project may have been opened before it existed.
    [Fact]
    public async Task LoadAsync_PrefersTheOpenProject_OverTheSavedFolder()
    {
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, Path.Combine(_folder, "src"));
        _workingDirectory.SetCurrent(_folder);
        var sut = CreateSut();

        await sut.LoadAsync();

        Assert.Equal(_folder, sut.WorkingDirectoryPath);
        Assert.NotNull(sut.Root);
    }

    [Fact]
    public void ANewProject_RebuildsTheTree()
    {
        var sut = CreateSut();

        _workingDirectory.SetCurrent(_folder);

        Assert.Equal(_folder, sut.WorkingDirectoryPath);
        Assert.NotNull(sut.Root);
    }

    [Fact]
    public void SelectingAFile_RaisesFileSelected_AndAFolderDoesNot()
    {
        var sut = CreateSut();
        _workingDirectory.SetCurrent(_folder);
        var selected = new List<string>();
        sut.FileSelected += selected.Add;

        sut.SelectedNode = sut.Root!.Children[0];
        sut.SelectedNode = sut.Root.Children[1];

        Assert.Equal([Path.Combine(_folder, "README.md")], selected);
    }

    [Fact]
    public async Task OpenFolder_OpensThatProject_ForTheWholeApp()
    {
        _folderPicker.FolderToReturn = _folder;
        var sut = CreateSut();

        await sut.OpenFolderCommand.ExecuteAsync(null);
        await sut.LoadAsync();

        Assert.Equal([_folder], _workingDirectory.SetCurrentCalls);
        Assert.Equal(_folder, await _settings.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory));
        Assert.Equal(_folder, sut.WorkingDirectoryPath);
        Assert.NotNull(sut.Root);
    }

    [Fact]
    public void WithNoProject_TheTreeSaysSo()
    {
        var sut = CreateSut();

        sut.RefreshTreeCommand.Execute(null);

        Assert.True(sut.HasNoProject);
        Assert.Null(sut.Root);
        Assert.Equal(string.Empty, sut.ProjectName);
        Assert.Equal("No project open.", sut.StatusMessage);
    }

    // One tree for both: a file chosen in the Project tool window opens as a tab on the Explorer
    // page, until the page is closed.
    [Fact]
    public void TheExplorerPage_OpensWhatTheSharedTreeSelects_UntilItCloses()
    {
        var tree = CreateSut();
        _workingDirectory.SetCurrent(_folder);
        var explorer = CreateExplorer(tree);

        tree.SelectedNode = tree.Root!.Children[1];
        Assert.Equal(Path.Combine(_folder, "README.md"), explorer.SelectedTab?.FilePath);
        Assert.Same(tree, explorer.Tree);

        explorer.OnNavigatedFrom();
        tree.SelectedNode = null;
        tree.SelectedNode = tree.Root.Children[1];
        Assert.Single(explorer.OpenTabs);
    }

    // The Explorer page is a tab that closes (T20). The open files outlive it (T22 follow-ups): a
    // new result's files still open as tabs, and the review still follows the selected one.
    [Fact]
    public void AClosedExplorerPage_LeavesTheOpenFilesFollowingTheResults()
    {
        var tree = CreateSut();
        _workingDirectory.SetCurrent(_folder);
        var explorer = CreateExplorer(tree);
        var review = explorer.AssistantPanel.Review;
        _promptResultStore.SetResult("first", [new ProposedFileChangeViewModel("README.md", "# todo", "# todo-cli")], _folder);

        explorer.OnNavigatedFrom();
        _promptResultStore.SetResult("second", [new ProposedFileChangeViewModel("src/Program.cs", "// todo", "// done")], _folder);

        Assert.Equal(2, explorer.Files.OpenTabs.Count);
        Assert.Null(review.Selected);

        explorer.Files.SelectedTab = explorer.Files.OpenTabs[1];
        Assert.Same(_promptResultStore.Files[0], review.Selected);

        // The first run's tab is kept, but its change isn't part of this result.
        explorer.Files.SelectedTab = explorer.Files.OpenTabs[0];
        Assert.Null(review.Selected);
    }
}

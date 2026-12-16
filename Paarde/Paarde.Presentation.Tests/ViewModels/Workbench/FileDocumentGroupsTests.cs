using Paarde.Core.Flow;
using Paarde.Core.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T21/T22 follow-ups: pinned and split centre tabs, a run's files opening
// as tabs, and the review following the selected file tab, all with no Explorer page open.
public class FileDocumentGroupsTests : IDisposable
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakePromptResultStore _promptResultStore = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLlmRunner _llm = new();
    private readonly string _folder;
    private readonly string _readme;
    private readonly string _program;
    private readonly TutorialViewModel _review;
    private readonly OpenFilesViewModel _files;
    private readonly WorkbenchDocumentsViewModel _documents;

    public FileDocumentGroupsTests()
    {
        _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeTests_").FullName, "todo-cli");
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        _readme = Path.Combine(_folder, "README.md");
        _program = Path.Combine(_folder, "src", "Program.cs");
        File.WriteAllText(_readme, "# todo");
        File.WriteAllText(_program, "// todo");
        _workingDirectory.SetCurrent(_folder);

        var tree = new ExplorerTreeViewModel(_settings, _promptResultStore, new FakeFolderPickerService(), _workingDirectory);
        _review = new TutorialViewModel(_promptResultStore, new FakeApplyOrchestrationService(), new FakeApplyHistoryLog(), new FakeDialogService(), _llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        _files = new OpenFilesViewModel(_llm, new FakeFileChangeApplyService(), new FakeDialogService(), new FakeLanguageServerSessionManager(), new FakeUiDispatcher(), tree, _review, results: _promptResultStore);
        var coordinator = new FlowCoordinator(new FakeNavigationService(), _workingDirectory, new FakeLocalSettingsService(), new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _documents = new WorkbenchDocumentsViewModel(coordinator, _files);
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private FileDocument Open(string path)
    {
        _documents.OpenFile(path);
        return Assert.IsType<FileDocument>(_documents.Selected);
    }

    [Fact]
    public void SplitRight_MovesTheTabToTheRightGroup_AndShowsItThere()
    {
        var readme = Open(_readme);
        var program = Open(_program);

        program.Tab.RequestSplitRightCommand.Execute(null);

        Assert.True(_documents.HasSplit);
        Assert.Equal([_documents.Step, readme], _documents.Documents);
        Assert.Equal([program], _documents.SplitDocuments);
        Assert.Same(program, _documents.SplitSelected);
        Assert.Same(readme, _documents.Selected);
        Assert.Same(program.Tab, _files.SelectedTab);
        Assert.False(program.Tab.RequestSplitRightCommand.CanExecute(null));
        Assert.True(program.Tab.RequestMoveLeftCommand.CanExecute(null));
    }

    [Fact]
    public void MoveToLeftGroup_BringsTheTabBack_AndTheSplitCloses()
    {
        Open(_readme);
        var program = Open(_program);
        program.Tab.RequestSplitRightCommand.Execute(null);

        program.Tab.RequestMoveLeftCommand.Execute(null);

        Assert.False(_documents.HasSplit);
        Assert.Empty(_documents.SplitDocuments);
        Assert.Null(_documents.SplitSelected);
        Assert.Same(program, _documents.Selected);
        Assert.Contains(program.Tab, _files.PrimaryGroupTabs);
    }

    [Fact]
    public void ClosingTheLastSplitTab_ClosesTheSplit()
    {
        Open(_readme);
        var program = Open(_program);
        program.Tab.RequestSplitRightCommand.Execute(null);

        _documents.CloseCommand.Execute(program);

        Assert.False(_documents.HasSplit);
        Assert.Null(_documents.DocumentFor(program.Tab));
        Assert.Single(_files.OpenTabs);
    }

    [Fact]
    public void AnOpenedSplitFile_IsBroughtForwardInItsGroup()
    {
        Open(_readme);
        var program = Open(_program);
        program.Tab.RequestSplitRightCommand.Execute(null);
        _documents.SelectStep();

        _documents.OpenFile(_program);

        Assert.Same(program, _documents.SplitSelected);
        Assert.Same(_documents.Step, _documents.Selected);
    }

    [Fact]
    public void Pinning_MovesTheTabFirstAfterTheStep_AndKeepsItSelected()
    {
        var readme = Open(_readme);
        var program = Open(_program);

        program.Tab.TogglePinCommand.Execute(null);

        Assert.True(program.IsPinned);
        Assert.Equal([_documents.Step, program, readme], _documents.Documents);
        Assert.Same(program, _documents.Selected);
    }

    [Fact]
    public void Unpinning_LeavesTheTabWhereItIs()
    {
        var readme = Open(_readme);
        var program = Open(_program);
        program.Tab.TogglePinCommand.Execute(null);

        program.Tab.TogglePinCommand.Execute(null);

        Assert.False(program.IsPinned);
        Assert.Equal([_documents.Step, program, readme], _documents.Documents);
    }

    // T22 follow-up (c): a run's files open as tabs in the background, with no Explorer page.
    [Fact]
    public void ARunsFiles_OpenAsTabs_WithoutTakingTheSelection()
    {
        var change = new ProposedFileChangeViewModel("README.md", "# todo-cli", "# todo");

        _promptResultStore.SetResult("tutorial", [change], _folder);

        var file = Assert.IsType<FileDocument>(_documents.Documents[1]);
        Assert.Same(change, file.Tab.PendingChange);
        Assert.Same(_documents.Step, _documents.Selected);
        Assert.Null(_review.Selected);
    }

    // T22 follow-up (b): the review shows the change of the file tab the user picks.
    [Fact]
    public void TheReview_FollowsTheSelectedFileTab()
    {
        var change = new ProposedFileChangeViewModel("README.md", "# todo-cli", "# todo");
        _promptResultStore.SetResult("tutorial", [change], _folder);

        _documents.Selected = _documents.Documents[1];

        Assert.Same(change, _review.Selected);
    }

    // And the review's file list picks the file's tab.
    [Fact]
    public void PickingAFileInTheReview_SelectsItsTab()
    {
        var change = new ProposedFileChangeViewModel("README.md", "# todo-cli", "# todo");
        _promptResultStore.SetResult("tutorial", [change], _folder);

        _review.SelectedFileListItem = change;

        Assert.Same(change, _files.SelectedTab?.PendingChange);
        Assert.Same(change, _review.Selected);
    }
}

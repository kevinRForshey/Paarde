using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T21 (R6.3, R6.4): open files are centre tabs next to the step tab.
public class FileDocumentTests : IDisposable
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakePromptResultStore _promptResultStore = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeLanguageServerSessionManager _languageServers = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLlmRunner _llm = new();
    private readonly string _folder;
    private readonly string _readme;
    private readonly string _program;
    private readonly TutorialViewModel _review;
    private readonly OpenFilesViewModel _files;
    private readonly WorkbenchDocumentsViewModel _documents;

    public FileDocumentTests()
    {
        _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeTests_").FullName, "todo-cli");
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        _readme = Path.Combine(_folder, "README.md");
        _program = Path.Combine(_folder, "src", "Program.cs");
        File.WriteAllText(_readme, "# todo");
        File.WriteAllText(_program, "// todo");
        _workingDirectory.SetCurrent(_folder);

        var tree = new ExplorerTreeViewModel(_settings, _promptResultStore, new FakeFolderPickerService(), _workingDirectory);
        _review = new TutorialViewModel(_promptResultStore, new FakeApplyOrchestrationService(), new FakeApplyHistoryLog(), _dialogs, _llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        _files = new OpenFilesViewModel(_llm, new FakeFileChangeApplyService(), _dialogs, _languageServers, new FakeUiDispatcher(), tree, _review);
        var coordinator = new FlowCoordinator(new FakeNavigationService(), _workingDirectory, new FakeLocalSettingsService(), new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _documents = new WorkbenchDocumentsViewModel(coordinator, _files);
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    [Fact]
    public void OpenFile_AddsATabAfterTheStepTab_AndSelectsIt()
    {
        _documents.OpenFile(_program);

        var file = Assert.IsType<FileDocument>(_documents.Selected);
        Assert.Equal([_documents.Step, file], _documents.Documents);
        Assert.Equal("Program.cs", file.Title);
        Assert.Equal("file:" + _program, file.Id);
        Assert.True(file.CanClose);
        Assert.Same(file.Tab, _files.SelectedTab);
    }

    [Fact]
    public void OpeningAnOpenFileAgain_SelectsItsTab()
    {
        _documents.OpenFile(_program);
        _documents.OpenFile(_readme);

        _documents.OpenFile(_program);

        Assert.Equal(3, _documents.Documents.Count);
        Assert.Equal("Program.cs", _documents.Selected.Title);
    }

    // R6.4: the breadcrumb says where the file is in the project.
    [Fact]
    public void TheBreadcrumb_IsTheProjectAndTheFilesFolders()
    {
        _documents.OpenFile(_program);

        var file = Assert.IsType<FileDocument>(_documents.Selected);
        Assert.Equal(["todo-cli", "src", "Program.cs"], file.PathSegments);
        Assert.Equal("todo-cli › src › Program.cs", file.Breadcrumb);
    }

    [Fact]
    public void AFileOutsideTheProject_IsShownByItsFolder()
    {
        Assert.Equal(["etc", "hosts"], FileDocument.SegmentsFor(Path.Combine(Path.GetTempPath(), "etc", "hosts"), _folder));
    }

    // R6.3: the dot for unsaved edits follows the file's editor.
    [Fact]
    public void EditingTheFile_MarksItsTabDirty()
    {
        _documents.OpenFile(_program);
        var file = Assert.IsType<FileDocument>(_documents.Selected);

        file.Tab.Content = "// changed";
        Assert.True(file.IsDirty);

        file.Tab.Content = "// todo";
        Assert.False(file.IsDirty);
    }

    [Fact]
    public void ClosingAFileTab_ClosesTheFile_AndSelectsItsLeftNeighbour()
    {
        _documents.OpenFile(_readme);
        _documents.OpenFile(_program);
        var closed = new List<WorkbenchDocument>();
        _documents.DocumentClosed += (_, d) => closed.Add(d);
        var program = _documents.Selected;

        _documents.CloseCommand.Execute(program);

        Assert.Equal("README.md", _documents.Selected.Title);
        Assert.Equal([program], closed);
        Assert.Single(_files.OpenTabs);
    }

    [Fact]
    public void ClosingADirtyFileTab_AsksFirst_AndKeepsItWhenCancelled()
    {
        _documents.OpenFile(_program);
        var file = Assert.IsType<FileDocument>(_documents.Selected);
        file.Tab.Content = "// changed";
        _dialogs.ConfirmResultToReturn = false;

        _documents.CloseCommand.Execute(file);

        Assert.NotNull(_dialogs.LastConfirmTitle);
        Assert.Same(file, _documents.Selected);
        Assert.Single(_files.OpenTabs);
    }

    // Quick Open and Spec ToDo still navigate to Explorer with a file; that now opens the file.
    [Fact]
    public void OpeningExplorerWithAFile_OpensTheFileInstead()
    {
        _documents.OpenToolPage(typeof(ExplorerViewModel), _program);
        Assert.Equal("Program.cs", _documents.Selected.Title);

        _documents.OpenToolPage(typeof(ExplorerViewModel), new LspLocation(_readme, new LspPosition(3, 0)));
        Assert.Equal("README.md", _documents.Selected.Title);
        Assert.Equal(new LspPosition(3, 0), _files.TakePendingCaretTarget());

        Assert.DoesNotContain(_documents.Documents, d => d is ToolPageDocument);
    }

    // WinUI: no shell docks tool windows, so the page still opens.
    [Fact]
    public void OpeningExplorerWithoutAFile_OpensThePage()
    {
        _documents.OpenToolPage(typeof(ExplorerViewModel));

        Assert.Equal("Explorer", _documents.Selected.Title);
    }

    // T22 (R2.2): where the shell docks tool windows, it's the Project tool window instead.
    [Fact]
    public void OpeningExplorerWithoutAFile_AsksForTheProjectWindow_WhenTheShellListens()
    {
        var requested = new List<string>();
        _documents.ToolWindowRequested += requested.Add;

        _documents.OpenToolPage(typeof(ExplorerViewModel));
        _documents.OpenToolPage(typeof(ExplorerViewModel), _program);

        Assert.Equal([ToolWindowCatalog.Project], requested);
        Assert.DoesNotContain(_documents.Documents, d => d is ToolPageDocument);
        Assert.Equal("Program.cs", _documents.Selected.Title);
    }

    // R6.3: a review's "View in diff" opens the file as a tab, whether or not Explorer is open.
    [Fact]
    public void AReviewLink_OpensTheFile_AtTheHunk()
    {
        var change = new ProposedFileChangeViewModel("src/Program.cs", "// todo", "// done");
        DiffHunk? scrolledTo = null;

        _review.OpenFileLink(change, change.DiffHunks[0]);
        var file = Assert.IsType<FileDocument>(_documents.Selected);
        file.Tab.ScrollToHunkRequested += h => scrolledTo = h;
        _review.OpenFileLink(change, change.DiffHunks[0]);

        Assert.Equal(_program, file.Tab.FilePath);
        Assert.Same(change, file.Tab.PendingChange);
        Assert.Same(change.DiffHunks[0], scrolledTo);
    }

    // Opening a file without showing it (a new result while Explorer is open) leaves the tab the
    // user is on in front.
    [Fact]
    public void OpeningAFileWithoutShowingIt_AddsItsTab_ButKeepsTheSelection()
    {
        _files.Open(_program, show: false);

        Assert.True(_documents.IsStepSelected);
        Assert.Contains(_documents.Documents, d => d is FileDocument);
    }

    // The language servers start with the first file opened in the project.
    [Fact]
    public void OpeningAFile_StartsTheLanguageServersForTheProject()
    {
        _documents.OpenFile(_program);

        Assert.Equal(_folder, _languageServers.LastStartedWorkingDirectoryPath);
    }

    [Fact]
    public void CtrlTab_SwitchesToTheTabUsedBefore()
    {
        _documents.OpenFile(_readme);
        _documents.OpenFile(_program);

        _documents.OpenSwitcher();
        Assert.True(_documents.IsSwitcherOpen);
        Assert.Equal(["Program.cs", "README.md", _documents.Step.Title], _documents.SwitcherItems.Select(d => d.Title));
        Assert.Equal("README.md", _documents.SwitcherHighlighted?.Title);

        _documents.AdvanceSwitcher();
        _documents.CommitSwitcher();

        Assert.False(_documents.IsSwitcherOpen);
        Assert.True(_documents.IsStepSelected);
    }

    [Fact]
    public void CtrlTab_WithOneTab_DoesNothing()
    {
        _documents.OpenSwitcher();

        Assert.False(_documents.IsSwitcherOpen);
    }

    [Fact]
    public void CtrlTab_LeavesOutClosedTabs()
    {
        _documents.OpenFile(_readme);
        _documents.OpenFile(_program);
        _documents.CloseCommand.Execute(_documents.Selected);

        _documents.OpenSwitcher();

        Assert.Equal(["README.md", _documents.Step.Title], _documents.SwitcherItems.Select(d => d.Title));
    }
}

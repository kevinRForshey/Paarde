using Paarde.Core.Models;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.ViewModels;

// specs/spec-todo T17.
public class SpecTodoViewModelTests : IDisposable
{
    private const string Spec =
        "# Roadmap\n" +
        "\n" +
        "## Epic: Engine\n" +
        "\n" +
        "- [x] Task: Parse\n" +
        "- [ ] Write\n" +
        "  - [x] Sub one\n" +
        "  - [ ] Sub two\n" +
        "\n" +
        "## Epic: UI\n" +
        "\n" +
        "- [ ] Page\n";

    private readonly FakeSpecFileService _fileService = new();
    private readonly FakeSpecFileWatcher _watcher = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeWorkingDirectoryContext _workingDirectoryContext = new();
    private readonly FakeFilePickerService _filePicker = new();
    private readonly FakeFolderPickerService _folderPicker = new();
    private readonly FakeDialogService _dialog = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly string _root;
    private readonly string _tasksPath;
    private readonly string _roadmapPath;

    public SpecTodoViewModelTests()
    {
        _root = Directory.CreateTempSubdirectory("PaardeSpecTodo_").FullName;
        Directory.CreateDirectory(Path.Combine(_root, "specs", "demo"));
        _tasksPath = Path.Combine(_root, "specs", "demo", "tasks.md");
        _roadmapPath = Path.Combine(_root, "ROADMAP.md");
        File.WriteAllText(_tasksPath, Spec);
        File.WriteAllText(_roadmapPath, "# Roadmap\n\n- [ ] Ship it\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private SpecTodoViewModel CreateSut() =>
        new(_fileService, () => _watcher, _settings, _workingDirectoryContext, _filePicker, _folderPicker, _dialog, _navigation, _dispatcher);

    private async Task<SpecTodoViewModel> OpenAsync(string? workingDirectory = null)
    {
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, workingDirectory ?? _root);
        var sut = CreateSut();
        await sut.RefreshAsync();
        return sut;
    }

    private static SpecTodoItemViewModel Row(SpecTodoViewModel sut, string title) =>
        sut.Checklist.RootItems.SelectMany(r => r.SelfAndDescendants()).First(r => r.Title == title);

    private static bool HasRow(SpecTodoViewModel sut, string title) =>
        sut.Checklist.RootItems.SelectMany(r => r.SelfAndDescendants()).Any(r => r.Title == title);

    private FakeUiDispatcher.FakeUiTimer ExternalChangeTimer =>
        _dispatcher.CreatedTimers.Single(t => t.Interval == SpecTodoViewModel.ExternalChangeDebounce);

    private FakeUiDispatcher.FakeUiTimer SettingsTimer =>
        _dispatcher.CreatedTimers.Single(t => t.Interval == SpecTodoViewModel.SettingsSaveDebounce);

    private async Task RaiseExternalChangeAsync(SpecTodoViewModel sut)
    {
        _watcher.RaiseChanged();
        _dispatcher.RunPending();
        Assert.True(ExternalChangeTimer.IsRunning);
        ExternalChangeTimer.Tick();
        await sut.LastOperation;
    }

    // ---------------------------------------------------------------- loading (R2)

    [Fact]
    public async Task Refresh_NoWorkingDirectory_ShowsTheEmptyState()
    {
        var sut = CreateSut();

        await sut.RefreshAsync();

        Assert.False(sut.HasDocument);
        Assert.True(sut.HasEmptyState);
        Assert.Equal("SpecTodo_NoWorkingDirectory".Resolve(), sut.EmptyStateMessage);
    }

    [Fact]
    public async Task Refresh_DirectoryWithoutSpecs_ShowsTheEmptyState()
    {
        var empty = Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName;

        var sut = await OpenAsync(empty);

        Assert.Empty(sut.Files.AvailableSpecs);
        Assert.Equal("SpecTodo_NoSpecs".Resolve(), sut.EmptyStateMessage);
    }

    [Fact]
    public async Task Refresh_OpensTheFirstDiscoveredSpec_TasksMdFirst()
    {
        var sut = await OpenAsync();

        Assert.Equal(["specs/demo/tasks.md", "ROADMAP.md"], sut.Files.AvailableSpecs.Select(o => o.DisplayPath));
        Assert.Equal(_tasksPath, sut.SelectedSpec?.FullPath);
        Assert.True(sut.HasDocument);
        Assert.Equal(_tasksPath, _watcher.WatchedPath);
        Assert.Equal("Roadmap", Assert.Single(sut.Checklist.RootItems).Title);
        Assert.Equal(["Engine", "UI"], sut.Checklist.RootItems[0].Children.Select(r => r.Title));
        Assert.Equal((2, 5), (sut.Checklist.DoneCount, sut.Checklist.TotalCount));
        Assert.Equal("2 of 5 done (40%)", sut.Checklist.ProgressText);
    }

    [Fact]
    public async Task Refresh_RestoresTheRememberedSpecAndViewStatePerWorkingDirectory()
    {
        var first = await OpenAsync();
        first.SelectedSpec = first.Files.AvailableSpecs.Single(o => o.FullPath == _roadmapPath);
        await first.LastOperation;
        first.Checklist.Filter = SpecTodoFilter.Open;
        first.AutoSave = true;

        var second = CreateSut();
        await second.RefreshAsync();

        Assert.Equal(_roadmapPath, second.OpenSpecPath);
        Assert.Equal(SpecTodoFilter.Open, second.Checklist.Filter);
        Assert.True(second.AutoSave);
    }

    [Fact]
    public async Task WorkingDirectoryChanged_SwitchesToThatDirectorysSpec()
    {
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        File.WriteAllText(Path.Combine(other, "TODO.md"), "- [ ] Other\n");
        var sut = await OpenAsync();

        _workingDirectoryContext.SetCurrent(other);
        _dispatcher.RunPending();
        await sut.LastOperation;

        Assert.Equal(other, sut.WorkingDirectoryPath);
        Assert.Equal(Path.Combine(other, "TODO.md"), sut.OpenSpecPath);
        Assert.Equal("Other", Assert.Single(sut.Checklist.RootItems).Title);
    }

    // ---------------------------------------------------------------- spec folder, file tree, document pane

    private static IEnumerable<SpecFileNodeViewModel> AllNodes(SpecTodoViewModel sut) =>
        sut.Files.SpecTree.SelectMany(n => n.SelfAndDescendants());

    [Fact]
    public async Task SpecTree_ListsEveryMarkdownFileUnderFoldersWithTheOpenFileSelected()
    {
        File.WriteAllText(Path.Combine(_root, "specs", "demo", "design.md"), "# Design\n");
        File.WriteAllText(Path.Combine(_root, "notes.md"), "# Notes\n");

        var sut = await OpenAsync();

        Assert.Equal(["specs", "notes.md", "ROADMAP.md"], sut.Files.SpecTree.Select(n => n.Name));
        var demo = Assert.Single(sut.Files.SpecTree[0].Children);
        Assert.True(demo.IsFolder);
        Assert.True(demo.IsExpanded);
        Assert.Equal(["design.md", "tasks.md"], demo.Children.Select(n => n.Name));
        Assert.Equal(_tasksPath, sut.Files.SelectedSpecNode?.File?.FullPath);
        Assert.Equal("4 Markdown files", sut.Files.SpecFileCountText);
        Assert.Equal(_root, sut.Files.SpecFolderPath);
        Assert.False(sut.Files.HasCustomSpecFolder);
    }

    [Fact]
    public async Task SpecTree_FilterKeepsMatchingFilesAndTheirFolders()
    {
        var sut = await OpenAsync();

        sut.Files.SpecFileFilter = "tasks";

        Assert.Equal(["tasks.md"], AllNodes(sut).Where(n => n.IsFile).Select(n => n.Name));
        Assert.Equal("specs", Assert.Single(sut.Files.SpecTree).Name);
        Assert.Equal("1 of 2 Markdown files", sut.Files.SpecFileCountText);
    }

    [Fact]
    public async Task SelectingAFileNode_OpensItsChecklist()
    {
        var sut = await OpenAsync();

        sut.Files.SelectedSpecNode = AllNodes(sut).First(n => n.Name == "ROADMAP.md");
        await sut.LastOperation;

        Assert.Equal(_roadmapPath, sut.SelectedSpec?.FullPath);
        Assert.Equal("Ship it", Assert.Single(sut.Checklist.RootItems).Children.Single().Title);
        Assert.Contains("Ship it", sut.DocumentText);
    }

    [Fact]
    public async Task ChooseSpecFolder_ListsThatFolderAndOpensItsFirstSpec()
    {
        var other = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PaardeSpecFolder_" + Guid.NewGuid().ToString("N")));
        try
        {
            Directory.CreateDirectory(Path.Combine(other.FullName, "a", "b"));
            var deep = Path.Combine(other.FullName, "a", "b", "plan.md");
            File.WriteAllText(deep, "# Plan\n\n- [ ] Deep task\n");
            var sut = await OpenAsync();

            _folderPicker.FolderToReturn = other.FullName;
            await sut.Files.ChooseSpecFolderCommand.ExecuteAsync(null);

            Assert.True(sut.Files.HasCustomSpecFolder);
            Assert.Equal(deep, sut.SelectedSpec?.FullPath);
            Assert.Equal("a/b/plan.md", sut.SelectedSpec?.DisplayPath.Replace('\\', '/'));
            Assert.True(HasRow(sut, "Deep task"));

            await sut.Files.UseWorkingDirectoryFolderCommand.ExecuteAsync(null);

            Assert.False(sut.Files.HasCustomSpecFolder);
            Assert.Equal(_root, sut.Files.SpecFolderPath);
            Assert.Equal(_tasksPath, sut.SelectedSpec?.FullPath);
        }
        finally
        {
            other.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task DocumentPane_ShowsUnsavedEditsAndFollowsTheSelectedItem()
    {
        var sut = await OpenAsync();
        Assert.Equal(Spec, sut.DocumentText);
        Assert.NotEmpty(sut.DocumentBlocks);

        sut.Checklist.ToggleCheckedCommand.Execute(Row(sut, "Page"));

        Assert.Contains("- [x] Page", sut.DocumentText);

        sut.Checklist.SelectedItem = Row(sut, "Page");
        Assert.Equal(11, sut.Checklist.SelectedSourceLine);
        sut.Checklist.SelectedItem = null;
        Assert.Equal(-1, sut.Checklist.SelectedSourceLine);
    }

    [Fact]
    public async Task SelectingAnotherSpecWithPendingChanges_AsksAndStaysWhenDeclined()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        _dialog.ConfirmResultToReturn = false;

        sut.SelectedSpec = sut.Files.AvailableSpecs.Single(o => o.FullPath == _roadmapPath);
        await sut.LastOperation;

        Assert.Equal(1, _dialog.ConfirmCallCount);
        Assert.Equal(_tasksPath, sut.OpenSpecPath);
        Assert.Equal(_tasksPath, sut.SelectedSpec?.FullPath);
        Assert.True(sut.HasPendingChanges);
    }

    [Fact]
    public async Task Browse_AddsAFileOutsideTheDiscoveredSetAndOpensIt()
    {
        var outside = Path.Combine(_root, "notes", "plan.markdown");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        File.WriteAllText(outside, "- [x] Browsed\n");
        _filePicker.FilesToReturn = [outside];
        var sut = await OpenAsync();

        await sut.Files.BrowseCommand.ExecuteAsync(null);

        Assert.Equal([".md", ".markdown"], Assert.Single(_filePicker.LastRequest!.Filters).Extensions);
        Assert.False(_filePicker.LastRequest.AllowMultiple);
        Assert.Equal(outside, sut.OpenSpecPath);
        Assert.Contains(sut.Files.AvailableSpecs, o => o.DisplayPath == "notes/plan.markdown");

        // Remembered for this directory (R2.2).
        var again = CreateSut();
        await again.RefreshAsync();
        Assert.Contains(again.Files.AvailableSpecs, o => o.FullPath == outside);
        Assert.Equal(outside, again.OpenSpecPath);
    }

    // ---------------------------------------------------------------- viewing (R3)

    [Fact]
    public async Task FilterOpen_HidesDoneItemsButKeepsTheirOpenAncestors()
    {
        var sut = await OpenAsync();

        sut.Checklist.Filter = SpecTodoFilter.Open;

        Assert.False(HasRow(sut, "Parse"));
        Assert.False(HasRow(sut, "Sub one"));
        Assert.True(HasRow(sut, "Sub two"));
        Assert.True(HasRow(sut, "Page"));
    }

    [Fact]
    public async Task FilterDone_ShowsOnlyDoneItemsAndTheirAncestors()
    {
        var sut = await OpenAsync();

        sut.Checklist.IsFilterDone = true;

        Assert.Equal(SpecTodoFilter.Done, sut.Checklist.Filter);
        Assert.True(HasRow(sut, "Parse"));
        Assert.True(HasRow(sut, "Sub one"));
        Assert.True(HasRow(sut, "Write")); // ancestor of a match
        Assert.False(HasRow(sut, "Sub two"));
        Assert.False(HasRow(sut, "UI"));
    }

    [Fact]
    public async Task Search_KeepsAncestorsOfMatchesVisibleAndExpanded()
    {
        var sut = await OpenAsync();
        Row(sut, "Write").IsExpanded = false;

        sut.Checklist.SearchText = "sub TWO";

        Assert.True(HasRow(sut, "Sub two"));
        Assert.False(HasRow(sut, "Sub one"));
        Assert.False(HasRow(sut, "UI"));
        Assert.True(Row(sut, "Write").IsExpanded);

        // Clearing the search brings back the remembered collapsed state.
        sut.Checklist.SearchText = string.Empty;
        Assert.False(Row(sut, "Write").IsExpanded);
    }

    [Fact]
    public async Task Search_MatchesKindNames()
    {
        var sut = await OpenAsync();

        sut.Checklist.SearchText = "subtask";

        Assert.True(HasRow(sut, "Sub one"));
        Assert.True(HasRow(sut, "Sub two"));
        Assert.False(HasRow(sut, "Page"));
    }

    [Fact]
    public async Task ByKindView_GroupsItemsUnderNonEmptyKindsWithTheirPath()
    {
        var sut = await OpenAsync();

        sut.Checklist.IsByKindView = true;

        Assert.Equal(["Epics", "Tasks", "Subtasks", "Sections"], sut.Checklist.RootItems.Select(g => g.Title));
        Assert.All(sut.Checklist.RootItems, g => Assert.True(g.IsGroupHeader));
        var subtasks = sut.Checklist.RootItems.Single(g => g.Title == "Subtasks");
        Assert.Equal("1/2", subtasks.CounterText);
        Assert.Equal("Roadmap › Engine › Write", subtasks.Children[0].PathText);
        Assert.All(subtasks.Children, r => Assert.Empty(r.Children));
    }

    [Fact]
    public async Task Rows_ShowStatusCountersAndKindBadges()
    {
        var sut = await OpenAsync();

        var write = Row(sut, "Write");
        Assert.Null(write.IsChecked);
        Assert.Equal("1/2", write.CounterText);
        Assert.Equal("Task", write.KindBadge);
        Assert.True(Row(sut, "Parse").IsDone);
        Assert.Equal(string.Empty, Row(sut, "Page").CounterText);
        Assert.Equal("Epic", Row(sut, "Engine").KindBadge);
    }

    [Fact]
    public async Task CollapseAllAndExpandState_ArePersistedPerSpec()
    {
        var sut = await OpenAsync();

        sut.Checklist.CollapseAllCommand.Execute(null);
        Assert.All(sut.Checklist.RootItems.SelectMany(r => r.SelfAndDescendants()).Where(r => r.HasChildren), r => Assert.False(r.IsExpanded));
        SettingsTimer.Tick();
        await sut.LastOperation;

        var again = CreateSut();
        await again.RefreshAsync();
        Assert.False(again.Checklist.RootItems[0].IsExpanded);
        Assert.False(Row(again, "Write").IsExpanded);

        again.Checklist.ExpandAllCommand.Execute(null);
        Assert.True(Row(again, "Write").IsExpanded);
    }

    // ---------------------------------------------------------------- checking (R4)

    [Fact]
    public async Task CheckingAPartialItem_ChecksItAndItsDescendants()
    {
        var sut = await OpenAsync();

        // The CheckBox would send false for an indeterminate box; the row toggles regardless.
        Row(sut, "Write").IsChecked = false;

        Assert.True(Row(sut, "Write").IsDone);
        Assert.True(Row(sut, "Sub two").IsDone);
        Assert.Equal((4, 5), (sut.Checklist.DoneCount, sut.Checklist.TotalCount));
        Assert.True(sut.HasPendingChanges);
        Assert.Equal("ToDo •", sut.PageTitle);
        Assert.True(Row(sut, "Sub two").IsModified);
    }

    [Fact]
    public async Task TogglingBackAndForth_LeavesNothingPending()
    {
        var sut = await OpenAsync();

        sut.Checklist.ToggleCheckedCommand.Execute(Row(sut, "Page"));
        sut.Checklist.ToggleCheckedCommand.Execute(Row(sut, "Page"));

        Assert.False(sut.HasPendingChanges);
        Assert.False(sut.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task MarkDoneAndNotDone_ApplyToTheSelectedItem()
    {
        var sut = await OpenAsync();
        Assert.False(sut.Checklist.MarkDoneCommand.CanExecute(null));

        sut.Checklist.SelectedItem = Row(sut, "Page");
        sut.Checklist.MarkDoneCommand.Execute(null);
        Assert.True(Row(sut, "Page").IsDone);
        Assert.Equal("Page", sut.Checklist.SelectedItem?.Title); // selection survives the rebuild

        sut.Checklist.MarkNotDoneCommand.Execute(null);
        Assert.False(Row(sut, "Page").IsDone);
    }

    [Fact]
    public async Task CheckingAPlainHeading_GivesItACheckbox()
    {
        File.WriteAllText(_tasksPath, "# Plan\n\n## Later\n\nSome prose.\n");
        var sut = await OpenAsync();

        Row(sut, "Later").IsChecked = true;
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal("# Plan\n\n## [x] Later\n\nSome prose.\n", File.ReadAllText(_tasksPath));
    }

    // ---------------------------------------------------------------- editing (R5)

    [Fact]
    public async Task EditingCommands_AreDisabledWithoutASelection()
    {
        var sut = await OpenAsync();

        Assert.True(sut.Checklist.AddItemCommand.CanExecute(null));
        Assert.False(sut.Checklist.AddChildCommand.CanExecute(null));
        Assert.False(sut.Checklist.EditItemCommand.CanExecute(null));
        Assert.False(sut.Checklist.DeleteCommand.CanExecute(null));
        Assert.False(sut.Checklist.MoveUpCommand.CanExecute(null));
        Assert.False(sut.Checklist.IndentCommand.CanExecute(null));
    }

    [Fact]
    public async Task MoveAndIndentCommands_FollowTheEditorRules()
    {
        var sut = await OpenAsync();

        sut.Checklist.SelectedItem = Row(sut, "Parse");
        Assert.False(sut.Checklist.MoveUpCommand.CanExecute(null));
        Assert.True(sut.Checklist.MoveDownCommand.CanExecute(null));
        Assert.False(sut.Checklist.IndentCommand.CanExecute(null));
        Assert.False(sut.Checklist.OutdentCommand.CanExecute(null));

        sut.Checklist.SelectedItem = Row(sut, "Write");
        Assert.True(sut.Checklist.IndentCommand.CanExecute(null));
        sut.Checklist.IndentCommand.Execute(null);

        Assert.Equal(["Write"], Row(sut, "Parse").Children.Select(r => r.Title));
        Assert.Equal("Write", sut.Checklist.SelectedItem?.Title);
        Assert.True(sut.Checklist.OutdentCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddItem_OpensTheEditorAndAddsASiblingAfterTheSelection()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Parse");

        sut.Checklist.AddItemCommand.Execute(null);
        var editor = Assert.IsType<SpecTodoItemEditorViewModel>(sut.Checklist.Editor);
        Assert.Equal(SpecTodoEditorMode.AddSibling, editor.Mode);
        Assert.False(editor.CommitCommand.CanExecute(null)); // blank title

        editor.Title = "Serialize";
        editor.CommitCommand.Execute(null);

        Assert.Null(sut.Checklist.Editor);
        Assert.Equal(["Parse", "Serialize", "Write"], Row(sut, "Engine").Children.Select(r => r.Title));
        Assert.Equal("Serialize", sut.Checklist.SelectedItem?.Title);
        Assert.True(sut.HasPendingChanges);
    }

    [Fact]
    public async Task AddChild_UnderAHeading_CanAddASubHeading()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "UI");

        sut.Checklist.AddChildCommand.Execute(null);
        var editor = sut.Checklist.Editor!;
        Assert.True(editor.CanChooseHeading);
        editor.Title = "Polish";
        editor.Kind = SpecItemKind.Story;
        editor.AsHeading = true;
        editor.CommitCommand.Execute(null);
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.EndsWith("- [ ] Page\n\n### Story: Polish\n", File.ReadAllText(_tasksPath));
    }

    [Fact]
    public async Task AddChild_UnderATaskListLine_OnlyOffersTaskListLines()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Page");

        sut.Checklist.AddChildCommand.Execute(null);

        Assert.False(sut.Checklist.Editor!.CanChooseHeading);
        Assert.Equal(SpecItemKind.Subtask, sut.Checklist.Editor.Kind);
        sut.Checklist.Editor.CancelCommand.Execute(null);
        Assert.Null(sut.Checklist.Editor);
        Assert.False(sut.HasPendingChanges);
    }

    [Fact]
    public async Task EditItem_RenamesAndChangesKind()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Page");

        sut.Checklist.EditItemCommand.Execute(null);
        sut.Checklist.Editor!.Title = "Main page";
        sut.Checklist.Editor.Kind = SpecItemKind.Bug;
        sut.Checklist.Editor.CommitCommand.Execute(null);
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.EndsWith("- [ ] Bug: Main page\n", File.ReadAllText(_tasksPath));
    }

    [Fact]
    public async Task Delete_AsksFirstAndSelectsANeighbour()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Write");

        _dialog.ConfirmResultToReturn = false;
        await sut.Checklist.DeleteCommand.ExecuteAsync(null);
        Assert.True(HasRow(sut, "Write"));
        Assert.Contains("2 sub-items", _dialog.LastConfirmMessage);

        _dialog.ConfirmResultToReturn = true;
        await sut.Checklist.DeleteCommand.ExecuteAsync(null);

        Assert.False(HasRow(sut, "Write"));
        Assert.False(HasRow(sut, "Sub one"));
        Assert.Equal("Parse", sut.Checklist.SelectedItem?.Title);
        Assert.True(sut.HasPendingChanges);
    }

    // ---------------------------------------------------------------- saving (R6)

    [Fact]
    public async Task Save_WritesOnlyTheChangedLinesAndUndoSaveRestores()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;

        await sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Spec.Replace("- [ ] Page", "- [x] Page"), File.ReadAllText(_tasksPath));
        Assert.False(sut.HasPendingChanges);
        Assert.False(Row(sut, "Page").IsModified);
        Assert.Equal(NotificationSeverity.Success, sut.StatusSeverity);
        Assert.True(sut.UndoSaveCommand.CanExecute(null));

        await sut.UndoSaveCommand.ExecuteAsync(null);

        Assert.Equal(Spec, File.ReadAllText(_tasksPath));
        Assert.False(Row(sut, "Page").IsDone);
        Assert.False(sut.UndoSaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task UndoSave_AfterTheFileChangedOnDisk_RefusesAndSaysWhy()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        await sut.SaveCommand.ExecuteAsync(null);
        File.WriteAllText(_tasksPath, "# Someone else\n");

        await sut.UndoSaveCommand.ExecuteAsync(null);

        Assert.Equal("# Someone else\n", File.ReadAllText(_tasksPath));
        Assert.Equal(NotificationSeverity.Warning, sut.StatusSeverity);
        Assert.False(sut.CanUndoSave);
    }

    [Fact]
    public async Task AutoSave_SavesAfterEveryChange()
    {
        var sut = await OpenAsync();
        sut.AutoSave = true;

        Row(sut, "Page").IsChecked = true;
        await sut.LastOperation;

        Assert.Contains("- [x] Page", File.ReadAllText(_tasksPath));
        Assert.False(sut.HasPendingChanges);
        Assert.False(sut.HasUnsavedChanges);
    }

    [Fact]
    public async Task Save_WhenTheFileChangedOnDisk_AsksBeforeOverwriting()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        File.WriteAllText(_tasksPath, Spec + "- [ ] Added elsewhere\n");

        _dialog.ConfirmResultToReturn = false;
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.Contains("Added elsewhere", File.ReadAllText(_tasksPath));
        Assert.True(sut.HasPendingChanges);
        Assert.True(sut.ExternalChangePending);

        _dialog.ConfirmResultToReturn = true;
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Spec.Replace("- [ ] Page", "- [x] Page"), File.ReadAllText(_tasksPath));
        Assert.False(sut.HasPendingChanges);
        Assert.False(sut.ExternalChangePending);
    }

    [Fact]
    public async Task Save_Failure_ShowsAnErrorAndKeepsPendingChanges()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        _fileService.WriteException = new UnauthorizedAccessException("read-only");

        await sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal(NotificationSeverity.Error, sut.StatusSeverity);
        Assert.Contains("read-only", sut.StatusMessage);
        Assert.True(sut.HasPendingChanges);
        Assert.Equal(Spec, File.ReadAllText(_tasksPath));
    }

    [Fact]
    public async Task Revert_DiscardsPendingChanges()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;

        await sut.RevertCommand.ExecuteAsync(null);

        Assert.False(sut.HasPendingChanges);
        Assert.False(Row(sut, "Page").IsDone);
    }

    [Fact]
    public async Task Reload_WithPendingChanges_AsksFirst()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        _dialog.ConfirmResultToReturn = false;

        await sut.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialog.ConfirmCallCount);
        Assert.True(sut.HasPendingChanges);
    }

    // ---------------------------------------------------------------- external changes (R7)

    [Fact]
    public async Task ExternalChange_WithoutPendingChanges_ReloadsKeepingSelection()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Page");
        File.WriteAllText(_tasksPath, Spec.Replace("- [ ] Page", "- [x] Page"));

        await RaiseExternalChangeAsync(sut);

        Assert.True(Row(sut, "Page").IsDone);
        Assert.Equal("Page", sut.Checklist.SelectedItem?.Title);
        Assert.False(sut.ExternalChangePending);
    }

    [Fact]
    public async Task ExternalChange_WithPendingChanges_WarnsAndKeepMineHidesIt()
    {
        var sut = await OpenAsync();
        Row(sut, "Parse").IsChecked = false;
        File.WriteAllText(_tasksPath, Spec + "- [ ] Added elsewhere\n");

        await RaiseExternalChangeAsync(sut);

        Assert.True(sut.ExternalChangePending);
        Assert.Equal(NotificationSeverity.Warning, sut.StatusSeverity);
        Assert.False(HasRow(sut, "Added elsewhere"));
        Assert.True(sut.HasPendingChanges);

        sut.KeepMineCommand.Execute(null);
        Assert.False(sut.ExternalChangePending);
        Assert.True(sut.HasPendingChanges);
    }

    [Fact]
    public async Task ExternalChange_ReloadDiscardMine_TakesTheDiskVersion()
    {
        var sut = await OpenAsync();
        Row(sut, "Parse").IsChecked = false;
        File.WriteAllText(_tasksPath, Spec + "- [ ] Added elsewhere\n");
        await RaiseExternalChangeAsync(sut);

        await sut.ReloadDiscardMineCommand.ExecuteAsync(null);

        Assert.True(HasRow(sut, "Added elsewhere"));
        Assert.True(Row(sut, "Parse").IsDone);
        Assert.False(sut.HasPendingChanges);
        Assert.False(sut.ExternalChangePending);
    }

    [Fact]
    public async Task OwnSave_ComingBackFromTheWatcher_IsIgnored()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        await sut.SaveCommand.ExecuteAsync(null);
        var reads = _fileService.ReadCount;

        await RaiseExternalChangeAsync(sut);

        Assert.Equal(reads + 1, _fileService.ReadCount);
        Assert.Equal("SpecTodo_Saved".Resolve(), sut.StatusMessage);
        Assert.True(sut.CanUndoSave);
    }

    [Fact]
    public async Task Deleted_ShowsAWarningAndKeepsPendingChanges()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;

        _watcher.RaiseDeleted();
        _dispatcher.RunPending();

        Assert.True(sut.SpecMissing);
        Assert.Equal(NotificationSeverity.Warning, sut.StatusSeverity);
        Assert.True(sut.HasPendingChanges);
    }

    [Fact]
    public async Task Renamed_OffersTheNewPathInThePicker()
    {
        var sut = await OpenAsync();
        var renamed = Path.Combine(_root, "specs", "demo", "tasks-v2.md");
        File.Move(_tasksPath, renamed);

        _watcher.RaiseRenamed(renamed);
        _dispatcher.RunPending();

        Assert.True(sut.SpecMissing);
        Assert.Contains(sut.Files.AvailableSpecs, o => o.FullPath == renamed);
        Assert.Equal(_tasksPath, sut.OpenSpecPath);
    }

    // ---------------------------------------------------------------- navigation (R1.3, R2.5, R3.9)

    [Fact]
    public async Task NavigatingAwayWithPendingChanges_IsGuardedAndThenDiscards()
    {
        var sut = await OpenAsync();
        Row(sut, "Page").IsChecked = true;
        Assert.True(sut.HasUnsavedChanges);

        sut.OnNavigatedFrom();

        Assert.False(sut.HasPendingChanges);
        Assert.False(Row(sut, "Page").IsDone);
        Assert.Equal(Spec, File.ReadAllText(_tasksPath));
    }

    [Fact]
    public async Task OpenInExplorer_PassesTheSpecPath()
    {
        var sut = await OpenAsync();

        sut.OpenInExplorerCommand.Execute(null);

        Assert.Equal(typeof(ExplorerViewModel).FullName, _navigation.LastPageKey);
        Assert.Equal(_tasksPath, _navigation.LastParameter);
    }

    [Fact]
    public async Task OpenItemInExplorer_PassesTheItemsLine_AndNeedsASaveAfterStructuralEdits()
    {
        var sut = await OpenAsync();
        sut.Checklist.SelectedItem = Row(sut, "Sub two");

        sut.OpenItemInExplorerCommand.Execute(null);

        Assert.Equal(new LspLocation(_tasksPath, new LspPosition(7, 0)), _navigation.LastParameter);

        sut.Checklist.SelectedItem = Row(sut, "Parse");
        sut.Checklist.MoveDownCommand.Execute(null);
        Assert.False(sut.OpenItemInExplorerCommand.CanExecute(null));

        await sut.SaveCommand.ExecuteAsync(null);
        sut.Checklist.SelectedItem = Row(sut, "Parse");
        Assert.True(sut.OpenItemInExplorerCommand.CanExecute(null));
    }

    [Fact]
    public async Task Dispose_DisposesTheWatcher()
    {
        var sut = await OpenAsync();

        sut.Dispose();

        Assert.True(_watcher.IsDisposed);
    }
}

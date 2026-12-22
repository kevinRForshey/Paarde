using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels;

// specs/tool-window-shell T20 (R2.2, R6.3, design §5): the project's file tree, taken out of
// ExplorerViewModel so the Project tool window can show it with no Explorer page open. A singleton:
// the tool window and the Explorer page share one tree, one selection and one folder. It follows
// the open project (IWorkingDirectoryContext.Changed) as well as the saved setting, since the tool
// window can stay open while the Project step changes folders.
//
// The tree is a gitignore-aware view of the working directory last picked (same persisted setting,
// via WorkingDirectorySettingsKeys, rather than IPromptResultStore.WorkingDirectoryPath - the tree
// should be browsable as soon as a folder is picked, not only after a prompt has run).
public partial class ExplorerTreeViewModel : ObservableObject
{
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IPromptResultStore _promptResultStore;
    private readonly IFolderPickerService _folderPickerService;
    private readonly IFlowCoordinator? _flowCoordinator;
    private readonly IWorkingDirectoryContext? _workingDirectoryContext;
    private readonly ILogger<ExplorerTreeViewModel> _logger;

    public ExplorerTreeViewModel(
        ILocalSettingsService localSettingsService,
        IPromptResultStore promptResultStore,
        IFolderPickerService folderPickerService,
        IWorkingDirectoryContext? workingDirectoryContext = null,
        IFlowCoordinator? flowCoordinator = null,
        ILogger<ExplorerTreeViewModel>? logger = null)
    {
        _localSettingsService = localSettingsService;
        _promptResultStore = promptResultStore;
        _folderPickerService = folderPickerService;
        _flowCoordinator = flowCoordinator;
        _workingDirectoryContext = workingDirectoryContext;
        _logger = logger ?? NullLogger<ExplorerTreeViewModel>.Instance;

        if (workingDirectoryContext is not null)
        {
            workingDirectoryContext.Changed += ShowFolder;
        }

        // specs/code-mode T5 (R5.10): DI passes the active mode's results. A switch re-marks the touched
        // files on the tree last read, without walking the folder again (NFR-2).
        if (promptResultStore is IActivePromptResults active)
        {
            active.Switched += (_, _) => RemarkTouched();
        }
    }

    // The folder walk behind Root, kept so the touched badges can be redone without re-reading it.
    private FileTreeEntry? _lastEntry;

    private HashSet<string> TouchedFullPaths() => _promptResultStore.Files
        .Select(file => ResolveFullPath(file.FilePath))
        .ToHashSet(StringComparer.Ordinal);

    private void RemarkTouched()
    {
        if (_lastEntry is null || Root is null)
        {
            return;
        }

        // As a rebuild does: the old nodes go, so the selection would point at an orphan. Not
        // reselected, since selecting a file node opens it.
        SelectedNode = null;
        Root = FileTreeNodeViewModel.FromEntry(_lastEntry, TouchedFullPaths());
    }

    // A file node was chosen (in either tree, or by a cross-file jump). The Explorer page opens it
    // as a tab; the Project tool window opens the page itself (it may not exist yet).
    public event Action<string>? FileSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectName))]
    private string workingDirectoryPath = string.Empty;

    // The tool window's header names the folder, not its full path (the path names the user).
    public string ProjectName => string.IsNullOrWhiteSpace(WorkingDirectoryPath)
        ? string.Empty
        : Path.GetFileName(Path.TrimEndingDirectorySeparator(WorkingDirectoryPath));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Nodes))]
    private FileTreeNodeViewModel? root;

    // The tree's top-level rows; never null, so the views' bindings have nothing null to log.
    public IReadOnlyList<FileTreeNodeViewModel> Nodes => Root?.Children ?? [];

    [ObservableProperty]
    private FileTreeNodeViewModel? selectedNode;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private NotificationSeverity statusSeverity = NotificationSeverity.Informational;

    // specs/sdd-workflow R8.4: with no project open, the empty state offers "Open a project"
    // (the flow's Project step) instead of pointing at a page that no longer exists.
    [ObservableProperty]
    private bool hasNoProject;

    partial void OnSelectedNodeChanged(FileTreeNodeViewModel? value)
    {
        if (value is { IsDirectory: false })
        {
            FileSelected?.Invoke(value.FullPath);
        }
    }

    [RelayCommand]
    private void OpenProject() => _flowCoordinator?.GoTo(FlowStep.Folder);

    // Builds the tree for the open project: the session's (IWorkingDirectoryContext), else the saved
    // folder. The singleton is made the first time the tool window shows, which can be after the
    // project was opened, and the setting isn't always saved by then (T20).
    // Rebuilding replaces every node, which collapses the tree and drops the selection, so a folder
    // that's already shown is left alone: the Project tool window opens a file by navigating to the
    // Explorer page, which loads again. Refresh (RefreshTreeCommand) always rebuilds.
    public async Task LoadAsync()
    {
        var path = _workingDirectoryContext?.CurrentPath is { Length: > 0 } current
            ? current
            : await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory) ?? string.Empty;
        ShowFolder(path);
    }

    // Also skips the rebuild when the project is set again to the folder already shown (the
    // flow's steps load their requests with it): the walk ran on the UI thread every time.
    private void ShowFolder(string path)
    {
        if (Root is not null && string.Equals(path, WorkingDirectoryPath, StringComparison.Ordinal))
        {
            return;
        }

        WorkingDirectoryPath = path;
        RefreshTree();
    }

    // A prompt run's files are resolved against the folder the tree shows.
    public string ResolveFullPath(string relativePath) => Path.GetFullPath(Path.Combine(ProjectFolder, relativePath));

    // The open project's folder, even before the tree has loaded: files open as centre tabs from
    // Quick Open or a review without the tree ever being shown (specs/tool-window-shell T21).
    public string ProjectFolder => !string.IsNullOrWhiteSpace(WorkingDirectoryPath)
        ? WorkingDirectoryPath
        : _workingDirectoryContext?.CurrentPath ?? string.Empty;

    // Selects the node for a file (a cross-file jump), if it's in the loaded tree.
    public void Reveal(string fullPath)
    {
        if (Root is not null && FileTreeNodeViewModel.FindByPath(Root, fullPath) is { } node)
        {
            SelectedNode = node;
        }
    }

    [RelayCommand]
    private void RefreshTree()
    {
        // Rebuilding Root below creates an entirely new node tree, so any previously selected node
        // would otherwise be left pointing at a stale, now-orphaned instance.
        SelectedNode = null;
        HasNoProject = string.IsNullOrWhiteSpace(WorkingDirectoryPath);

        if (HasNoProject)
        {
            Root = null;
            StatusMessage = "Explorer_NoWorkingDirectory".Resolve();
            StatusSeverity = NotificationSeverity.Warning;
            return;
        }

        if (!Directory.Exists(WorkingDirectoryPath))
        {
            Root = null;
            StatusMessage = string.Format("Explorer_WorkingDirectoryNotFound".Resolve(), WorkingDirectoryPath);
            StatusSeverity = NotificationSeverity.Error;
            return;
        }

        try
        {
            _lastEntry = FileTreeBuilder.Build(WorkingDirectoryPath);
            Root = FileTreeNodeViewModel.FromEntry(_lastEntry, TouchedFullPaths());
            StatusMessage = string.Empty;
            StatusSeverity = NotificationSeverity.Informational;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to read the working directory {WorkingDirectory} while building the Explorer tree.", WorkingDirectoryPath);
            Root = null;
            StatusMessage = string.Format("Explorer_LoadFailed".Resolve(), ex.Message);
            StatusSeverity = NotificationSeverity.Error;
        }
    }

    // Lets the user pick a working directory from the tree itself, rather than only ever
    // inheriting whichever one the Project step last saved. It opens that project for the whole
    // app, as the Project step does, so the toolbar, the flow and the tree agree (T20).
    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        var path = await _folderPickerService.PickFolderAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, path);
        if (_workingDirectoryContext is null)
        {
            ShowFolder(path);
        }
        else
        {
            // Changed calls ShowFolder.
            _workingDirectoryContext.SetCurrent(path);
        }
    }
}

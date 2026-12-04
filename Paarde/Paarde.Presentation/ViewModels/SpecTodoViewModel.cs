using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels;

// The Spec ToDo page (specs/spec-todo): a Markdown spec shown as an editable checklist, written
// back losslessly through Paarde.Core.SpecTodo. A DI singleton like TerminalViewModel so pending
// changes and the file watcher survive navigating away and back.
//
// Every mutation goes through Apply: run a SpecEditor operation, rebuild the rows from the
// document (specs are small; rebuilding avoids a diffing layer), then auto-save if enabled.
public partial class SpecTodoViewModel : ObservableObject, INavigationAware, IConfirmNavigationAway, IDisposable
{
    internal static readonly TimeSpan ExternalChangeDebounce = TimeSpan.FromMilliseconds(300);
    internal static readonly TimeSpan SettingsSaveDebounce = TimeSpan.FromMilliseconds(500);

    private static readonly FilePickerRequest BrowseRequest = new(
        "Open a spec",
        AllowMultiple: false,
        [new FileTypeFilter("Markdown", [".md", ".markdown"])]);

    private readonly ISpecFileService _fileService;
    private readonly ISpecFileWatcher _watcher;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IWorkingDirectoryContext _workingDirectoryContext;
    private readonly IFilePickerService _filePickerService;
    private readonly IFolderPickerService _folderPickerService;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger<SpecTodoViewModel> _logger;
    private readonly IUiTimer _externalChangeTimer;
    private readonly IUiTimer _settingsSaveTimer;

    private Dictionary<string, SpecTodoWorkspaceState>? _workspaces;
    private SpecTodoWorkspaceState _state = new();
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);

    // Spec-file tree folders the user collapsed (relative paths); in memory only.
    private readonly HashSet<string> _collapsedFolders = new(StringComparer.Ordinal);
    private bool _syncingSpecTree;

    private string? _specPath;
    private SpecFileSnapshot? _snapshot;
    private SpecDocument? _document;
    private SpecEditor? _editor;

    // The file's text before the last save, for Undo Save (R6.6). One level only.
    private string? _undoText;

    // True while state is being copied into properties, so their change handlers don't write it back.
    private bool _restoring;
    private bool _rebuilding;
    private bool _isSaving;
    private bool _saveAgain;
    private bool _disposed;

    [ObservableProperty]
    private string workingDirectoryPath = string.Empty;

    [ObservableProperty]
    private SpecFileOption? selectedSpec;

    [ObservableProperty]
    private SpecTodoItemViewModel? selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHierarchyView), nameof(IsByKindView))]
    private SpecTodoViewMode viewMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll), nameof(IsFilterOpen), nameof(IsFilterDone))]
    private SpecTodoFilter filter;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private int doneCount;

    [ObservableProperty]
    private int totalCount;

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    private string progressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges), nameof(PageTitle))]
    private bool hasPendingChanges;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges))]
    private bool autoSave;

    [ObservableProperty]
    private bool externalChangePending;

    // The open spec was deleted or renamed away on disk (R7.5).
    [ObservableProperty]
    private bool specMissing;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private NotificationSeverity statusSeverity = NotificationSeverity.Informational;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyState))]
    private string emptyStateMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorOpen))]
    private SpecTodoItemEditorViewModel? editor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument), nameof(IsDocumentPaneVisible))]
    private bool isLoaded;

    // The folder the spec-file tree lists: the chosen spec folder, else the working directory.
    [ObservableProperty]
    private string specFolderPath = string.Empty;

    [ObservableProperty]
    private SpecFileNodeViewModel? selectedSpecNode;

    [ObservableProperty]
    private string specFileFilter = string.Empty;

    [ObservableProperty]
    private string specFileCountText = string.Empty;

    [ObservableProperty]
    private bool showSpecFiles = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocumentPaneVisible))]
    private bool showDocument = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocumentSourceMode), nameof(IsDocumentRenderedMode))]
    private bool documentAsSource;

    // The open spec's Markdown as it stands, unsaved edits included.
    [ObservableProperty]
    private string documentText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<MarkdownBlock> documentBlocks = [];

    // 0-based source line of the selected checklist item, for the document pane to scroll to and
    // highlight; -1 when nothing is selected or line numbers went stale after a structural edit.
    [ObservableProperty]
    private int selectedSourceLine = -1;

    public SpecTodoViewModel(
        ISpecFileService fileService,
        Func<ISpecFileWatcher> watcherFactory,
        ILocalSettingsService localSettingsService,
        IWorkingDirectoryContext workingDirectoryContext,
        IFilePickerService filePickerService,
        IFolderPickerService folderPickerService,
        IDialogService dialogService,
        INavigationService navigationService,
        IUiDispatcher uiDispatcher,
        ILogger<SpecTodoViewModel>? logger = null)
    {
        _fileService = fileService;
        _watcher = watcherFactory();
        _localSettingsService = localSettingsService;
        _workingDirectoryContext = workingDirectoryContext;
        _filePickerService = filePickerService;
        _folderPickerService = folderPickerService;
        _dialogService = dialogService;
        _navigationService = navigationService;
        _uiDispatcher = uiDispatcher;
        _logger = logger ?? NullLogger<SpecTodoViewModel>.Instance;

        _externalChangeTimer = uiDispatcher.CreateTimer(ExternalChangeDebounce, OnExternalChangeTimerTick);
        _settingsSaveTimer = uiDispatcher.CreateTimer(SettingsSaveDebounce, OnSettingsSaveTimerTick);

        _watcher.Changed += OnWatcherChanged;
        _watcher.Deleted += OnWatcherDeleted;
        _watcher.Renamed += OnWatcherRenamed;
        _workingDirectoryContext.Changed += OnWorkingDirectoryChanged;
    }

    public ObservableCollection<SpecFileOption> AvailableSpecs { get; } = new();

    // AvailableSpecs as a folder tree (filtered by SpecFileFilter), for the spec-file pane.
    public ObservableCollection<SpecFileNodeViewModel> SpecTree { get; } = new();

    public bool HasCustomSpecFolder => _state.SpecFolder is not null;

    public bool IsDocumentPaneVisible => ShowDocument && HasDocument;

    public bool IsDocumentSourceMode
    {
        get => DocumentAsSource;
        set => DocumentAsSource = value;
    }

    public bool IsDocumentRenderedMode
    {
        get => !DocumentAsSource;
        set => DocumentAsSource = !value;
    }

    // What the tree binds to, already filtered and (in By-Kind view) grouped.
    public ObservableCollection<SpecTodoItemViewModel> RootItems { get; } = new();

    // The last asynchronous operation started from a synchronous entry point (navigation, a
    // working-directory change, a selection change), so tests can await it.
    internal Task LastOperation { get; private set; } = Task.CompletedTask;

    public string PageTitle => HasPendingChanges ? "Spec ToDo •" : "Spec ToDo";

    public bool HasUnsavedChanges => HasPendingChanges && !AutoSave;

    public bool HasDocument => IsLoaded;

    public bool HasEmptyState => EmptyStateMessage.Length > 0;

    public bool IsEditorOpen => Editor is not null;

    public bool CanUndoSave => _undoText is not null && !HasPendingChanges && !_isSaving;

    public string? OpenSpecPath => _specPath;

    public bool IsHierarchyView
    {
        get => ViewMode == SpecTodoViewMode.Hierarchy;
        set
        {
            if (value)
            {
                ViewMode = SpecTodoViewMode.Hierarchy;
            }
        }
    }

    public bool IsByKindView
    {
        get => ViewMode == SpecTodoViewMode.ByKind;
        set
        {
            if (value)
            {
                ViewMode = SpecTodoViewMode.ByKind;
            }
        }
    }

    public bool IsFilterAll
    {
        get => Filter == SpecTodoFilter.All;
        set
        {
            if (value)
            {
                Filter = SpecTodoFilter.All;
            }
        }
    }

    public bool IsFilterOpen
    {
        get => Filter == SpecTodoFilter.Open;
        set
        {
            if (value)
            {
                Filter = SpecTodoFilter.Open;
            }
        }
    }

    public bool IsFilterDone
    {
        get => Filter == SpecTodoFilter.Done;
        set
        {
            if (value)
            {
                Filter = SpecTodoFilter.Done;
            }
        }
    }

    // ---------------------------------------------------------------- navigation (R1, R2.3)

    public void OnNavigatedTo(object parameter) => Track(RefreshAsync());

    // The shell's "Discard unsaved edits?" dialog (IConfirmNavigationAway) has already been
    // answered with "Leave without saving" when this runs with pending changes, so discard them
    // to match what the dialog said. With auto-save on there is nothing to discard.
    public void OnNavigatedFrom()
    {
        if (HasUnsavedChanges && _snapshot is not null)
        {
            ApplySnapshot(_snapshot, SelectedItem?.Key);
            SetStatus("SpecTodo_Discarded".Resolve(), NotificationSeverity.Informational);
        }
    }

    // Reads the saved working directory and (re)opens its spec; when the directory hasn't changed,
    // only refreshes the picker so specs created since the last visit show up.
    public async Task RefreshAsync()
    {
        string workingDirectory;
        try
        {
            workingDirectory = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory) ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogError(ex, "Failed to load the saved working directory for Spec ToDo.");
            workingDirectory = string.Empty;
        }

        if (_workspaces is not null && SamePath(workingDirectory, WorkingDirectoryPath) && (_specPath is not null || HasCustomSpecFolder))
        {
            await RefreshAvailableSpecsAsync();
            return;
        }

        await SwitchWorkingDirectoryAsync(workingDirectory);
    }

    private void OnWorkingDirectoryChanged(string path) =>
        _uiDispatcher.Post(() =>
        {
            if (!SamePath(path, WorkingDirectoryPath) || _workspaces is null)
            {
                Track(SwitchWorkingDirectoryAsync(path));
            }
        });

    private async Task SwitchWorkingDirectoryAsync(string workingDirectory)
    {
        if (HasUnsavedChanges && _document is not null)
        {
            var save = await _dialogService.ConfirmAsync(
                "SpecTodo_SwitchTitle".Resolve(),
                string.Format("SpecTodo_SwitchMessage".Resolve(), Path.GetFileName(_specPath)),
                "SpecTodo_Save".Resolve(),
                "SpecTodo_Discard".Resolve());
            if (save)
            {
                await SaveCoreAsync();
            }
        }

        await EnsureWorkspacesLoadedAsync();

        WorkingDirectoryPath = workingDirectory;
        _state = string.IsNullOrWhiteSpace(workingDirectory) ? new SpecTodoWorkspaceState() : GetOrCreateState(workingDirectory);

        _restoring = true;
        try
        {
            AutoSave = _state.AutoSave;
            Filter = _state.Filter;
            ViewMode = _state.ViewMode;
            ShowSpecFiles = _state.ShowSpecFiles;
            ShowDocument = _state.ShowDocument;
            DocumentAsSource = _state.DocumentAsSource;
            SearchText = string.Empty;
            SpecFileFilter = string.Empty;
        }
        finally
        {
            _restoring = false;
        }

        CloseSpec();
        _collapsedFolders.Clear();
        UpdateSpecFolder();

        if (string.IsNullOrWhiteSpace(SpecFolderPath) || !Directory.Exists(SpecFolderPath))
        {
            AvailableSpecs.Clear();
            RebuildSpecTree();
            SetSelectedSpecSilently(null);
            EmptyStateMessage = "SpecTodo_NoWorkingDirectory".Resolve();
            return;
        }

        await RefreshAvailableSpecsAsync();

        var remembered = _state.SpecPath is { } p && File.Exists(p)
            ? FindOrAddOption(p)
            : null;
        var target = remembered ?? AvailableSpecs.FirstOrDefault();
        if (target is null)
        {
            SetSelectedSpecSilently(null);
            EmptyStateMessage = "SpecTodo_NoSpecs".Resolve();
            return;
        }

        SetSelectedSpecSilently(target);
        await OpenSpecAsync(target.FullPath, selectKey: null);
    }

    // The chosen spec folder when it still exists, else the working directory.
    private void UpdateSpecFolder()
    {
        SpecFolderPath = _state.SpecFolder is { } folder && Directory.Exists(folder) ? folder : WorkingDirectoryPath;
        OnPropertyChanged(nameof(HasCustomSpecFolder));
        UseWorkingDirectoryFolderCommand.NotifyCanExecuteChanged();
    }

    // "Choose Folder…": list every Markdown file under a folder, in all subfolders.
    [RelayCommand]
    private async Task ChooseSpecFolderAsync()
    {
        var folder = await _folderPickerService.PickFolderAsync();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return;
        }

        await SetSpecFolderAsync(SamePath(folder, WorkingDirectoryPath) ? null : NormalizePath(folder));
    }

    [RelayCommand(CanExecute = nameof(HasCustomSpecFolder))]
    private Task UseWorkingDirectoryFolderAsync() => SetSpecFolderAsync(null);

    [RelayCommand]
    private Task RefreshSpecFilesAsync() => RefreshAvailableSpecsAsync();

    private async Task SetSpecFolderAsync(string? folder)
    {
        _state.SpecFolder = folder;
        PersistStateNow();
        _collapsedFolders.Clear();
        SpecFileFilter = string.Empty;
        UpdateSpecFolder();
        await RefreshAvailableSpecsAsync();

        // Keep the open spec when it is in the new folder; otherwise open the folder's best spec.
        if (_specPath is not null && IsUnder(_specPath, SpecFolderPath))
        {
            return;
        }

        var target = AvailableSpecs.FirstOrDefault(o => IsUnder(o.FullPath, SpecFolderPath));
        if (target is null)
        {
            if (_specPath is null)
            {
                EmptyStateMessage = "SpecTodo_NoSpecs".Resolve();
            }

            return;
        }

        if (HasUnsavedChanges && !await ConfirmDiscardAsync())
        {
            return;
        }

        SetSelectedSpecSilently(target);
        await OpenSpecAsync(target.FullPath, selectKey: null);
    }

    private async Task RefreshAvailableSpecsAsync()
    {
        var folder = SpecFolderPath;
        IReadOnlyList<string> discovered;
        try
        {
            discovered = await Task.Run(() => SpecFileDiscovery.DiscoverAll(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Spec discovery failed in {Directory}.", folder);
            discovered = [];
        }

        if (!SamePath(folder, SpecFolderPath))
        {
            return; // switched again while discovering
        }

        var paths = discovered.ToList();
        foreach (var extra in _state.ExtraSpecPaths)
        {
            if (File.Exists(extra) && !paths.Any(d => SamePath(d, extra)))
            {
                paths.Add(extra);
            }
        }

        if (_specPath is not null && !paths.Any(d => SamePath(d, _specPath)))
        {
            paths.Add(_specPath);
        }

        var selected = SelectedSpec?.FullPath;
        AvailableSpecs.Clear();
        foreach (var path in paths)
        {
            AvailableSpecs.Add(new SpecFileOption(path, DisplayPathFor(path)));
        }

        SetSelectedSpecSilently(selected is null ? null : AvailableSpecs.FirstOrDefault(o => SamePath(o.FullPath, selected)));
        RebuildSpecTree();
    }

    partial void OnSelectedSpecChanged(SpecFileOption? oldValue, SpecFileOption? newValue)
    {
        SyncSpecTreeSelection();
        if (_restoring || newValue is null || SamePath(newValue.FullPath, _specPath))
        {
            return;
        }

        Track(ChangeSpecAsync(oldValue, newValue));
    }

    private async Task ChangeSpecAsync(SpecFileOption? oldValue, SpecFileOption newValue)
    {
        if (HasUnsavedChanges && !await ConfirmDiscardAsync())
        {
            SetSelectedSpecSilently(oldValue);
            return;
        }

        await OpenSpecAsync(newValue.FullPath, selectKey: null);
    }

    // ---------------------------------------------------------------- loading (R2, R7)

    private async Task OpenSpecAsync(string path, string? selectKey)
    {
        SpecFileSnapshot snapshot;
        try
        {
            snapshot = await _fileService.ReadAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to read spec {Path}.", path);
            SetStatus(string.Format("SpecTodo_ReadError".Resolve(), ex.Message), NotificationSeverity.Error);
            if (!SamePath(path, _specPath))
            {
                CloseSpec();
                EmptyStateMessage = string.Format("SpecTodo_ReadError".Resolve(), ex.Message);
            }

            return;
        }

        var switching = !SamePath(path, _specPath);
        _specPath = path;
        if (switching)
        {
            _undoText = null;
            LoadCollapsedKeys();
            ClearStatus();
        }

        EmptyStateMessage = string.Empty;
        ApplySnapshot(snapshot, selectKey);

        _state.SpecPath = path;
        PersistStateNow();

        try
        {
            _watcher.Watch(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Can't watch spec {Path}; external changes won't be picked up until Save.", path);
        }
    }

    private void ApplySnapshot(SpecFileSnapshot snapshot, string? selectKey)
    {
        _snapshot = snapshot;
        _document = SpecParser.Parse(snapshot.Text);
        _editor = new SpecEditor(_document);
        Editor = null;
        ExternalChangePending = false;
        SpecMissing = false;
        IsLoaded = true;
        RebuildRows(selectItem: null, selectKey);
        UpdatePendingState();
    }

    private void CloseSpec()
    {
        _watcher.Stop();
        _externalChangeTimer.Stop();
        _specPath = null;
        _snapshot = null;
        _document = null;
        _editor = null;
        _undoText = null;
        Editor = null;
        ExternalChangePending = false;
        SpecMissing = false;
        IsLoaded = false;
        _collapsed.Clear();
        RebuildRows(null, null);
        UpdatePendingState();
        ClearStatus();
    }

    private void OnWatcherChanged() =>
        _uiDispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _externalChangeTimer.Stop();
            _externalChangeTimer.Start();
        });

    private void OnWatcherDeleted() =>
        _uiDispatcher.Post(() =>
        {
            if (_disposed || _specPath is null)
            {
                return;
            }

            SpecMissing = true;
            SetStatus(string.Format("SpecTodo_Deleted".Resolve(), Path.GetFileName(_specPath)), NotificationSeverity.Warning);
        });

    private void OnWatcherRenamed(string newPath) =>
        _uiDispatcher.Post(() =>
        {
            if (_disposed || _specPath is null)
            {
                return;
            }

            SpecMissing = true;
            SetStatus(string.Format("SpecTodo_Renamed".Resolve(), Path.GetFileName(_specPath), DisplayPathFor(newPath)), NotificationSeverity.Warning);

            // Offer the new name in the picker (R7.5) without opening it: pending changes stay.
            if (File.Exists(newPath) && !AvailableSpecs.Any(o => SamePath(o.FullPath, newPath)))
            {
                AvailableSpecs.Add(new SpecFileOption(newPath, DisplayPathFor(newPath)));
                RebuildSpecTree();
            }
        });

    private void OnExternalChangeTimerTick()
    {
        _externalChangeTimer.Stop();
        Track(CheckExternalChangeAsync());
    }

    // R7.1 / R7.2: our own writes come back as the snapshot's text and are ignored.
    internal async Task CheckExternalChangeAsync()
    {
        if (_specPath is not { } path || _snapshot is null)
        {
            return;
        }

        SpecFileSnapshot current;
        try
        {
            current = await _fileService.ReadAsync(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return; // the Deleted event reports this
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to re-read spec {Path} after a change on disk.", path);
            return;
        }

        if (!SamePath(path, _specPath) || _snapshot is null)
        {
            return;
        }

        if (SpecMissing)
        {
            SpecMissing = false;
            ClearStatus();
        }

        if (current.Text == _snapshot.Text)
        {
            _snapshot = current; // same text, newer timestamp
            return;
        }

        if (!HasPendingChanges && !_isSaving)
        {
            ApplySnapshot(current, SelectedItem?.Key);
            _undoText = null;
            OnPropertyChanged(nameof(CanUndoSave));
            SetStatus("SpecTodo_ReloadedExternal".Resolve(), NotificationSeverity.Informational);
        }
        else
        {
            ExternalChangePending = true;
            SetStatus("SpecTodo_ExternalChange".Resolve(), NotificationSeverity.Warning);
        }
    }

    // ---------------------------------------------------------------- rows (R3)

    private void RebuildRows(SpecItem? selectItem, string? selectKey)
    {
        _rebuilding = true;
        try
        {
            RootItems.Clear();
            SpecTodoItemViewModel? toSelect = null;

            if (_document is not null)
            {
                var rows = ViewMode == SpecTodoViewMode.ByKind ? BuildByKind() : BuildHierarchy();
                foreach (var row in rows)
                {
                    RootItems.Add(row);
                }

                var all = RootItems.SelectMany(r => r.SelfAndDescendants()).Where(r => !r.IsGroupHeader).ToList();
                toSelect = selectItem is not null
                    ? all.FirstOrDefault(r => ReferenceEquals(r.Item, selectItem))
                    : selectKey is not null ? all.FirstOrDefault(r => r.Key == selectKey) : null;
            }

            SelectedItem = toSelect;
            UpdateProgress();
        }
        finally
        {
            _rebuilding = false;
        }

        NotifyCommands();
    }

    private void RebuildKeepingSelection() => RebuildRows(SelectedItem?.Item, null);

    private List<SpecTodoItemViewModel> BuildHierarchy()
    {
        var searching = !string.IsNullOrWhiteSpace(SearchText);
        var rows = new List<SpecTodoItemViewModel>();
        foreach (var item in _document!.Root.ChildItems)
        {
            if (BuildRow(item, searching) is { } row)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private SpecTodoItemViewModel? BuildRow(SpecItem item, bool searching)
    {
        var children = new List<SpecTodoItemViewModel>();
        foreach (var child in item.ChildItems)
        {
            if (BuildRow(child, searching) is { } row)
            {
                children.Add(row);
            }
        }

        if (!Matches(item) && children.Count == 0)
        {
            return null;
        }

        var result = SpecTodoItemViewModel.ForItem(item, showPath: false, Toggle, OnRowExpandedChanged);
        result.CanLocate = CanLocate(item);
        foreach (var child in children)
        {
            result.Children.Add(child);
        }

        // Ancestors of search matches are expanded (R3.6) without touching the remembered state.
        result.SetExpandedSilently(children.Count > 0 && (searching || !_collapsed.Contains(result.Key)));
        return result;
    }

    private List<SpecTodoItemViewModel> BuildByKind()
    {
        var rows = new List<SpecTodoItemViewModel>();
        var items = _document!.AllItems().ToList();
        foreach (var kind in Enum.GetValues<SpecItemKind>())
        {
            var matches = items.Where(i => i.Kind == kind && Matches(i)).ToList();
            if (matches.Count == 0)
            {
                continue;
            }

            var group = SpecTodoItemViewModel.ForGroup(
                kind,
                done: matches.Count(i => i.Status == SpecItemStatus.Done),
                total: matches.Count(i => i.Status != SpecItemStatus.None),
                OnRowExpandedChanged);
            foreach (var item in matches)
            {
                var row = SpecTodoItemViewModel.ForItem(item, showPath: true, Toggle, OnRowExpandedChanged);
                row.CanLocate = CanLocate(item);
                group.Children.Add(row);
            }

            group.SetExpandedSilently(!string.IsNullOrWhiteSpace(SearchText) || !_collapsed.Contains(group.Key));
            rows.Add(group);
        }

        return rows;
    }

    // Filter (R3.5) and search (R3.6) on the item itself; ancestors are kept by the builders.
    private bool Matches(SpecItem item)
    {
        var status = item.Status;
        var filterMatch = Filter switch
        {
            SpecTodoFilter.Open => status is SpecItemStatus.Open or SpecItemStatus.Partial,
            SpecTodoFilter.Done => status == SpecItemStatus.Done,
            _ => true,
        };
        if (!filterMatch)
        {
            return false;
        }

        var search = SearchText.Trim();
        return search.Length == 0
            || item.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
            || item.Kind.DisplayName().Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    // Line numbers come from the last parse, so they go stale once lines are added or removed.
    private bool CanLocate(SpecItem item) => item.SourceLine >= 0 && _document is { StructureModified: false };

    private void UpdateProgress()
    {
        var (done, total) = _document?.Progress() ?? (0, 0);
        DoneCount = done;
        TotalCount = total;
        ProgressPercent = total == 0 ? 0 : Math.Round(done * 100.0 / total);
        ProgressText = _document is null ? string.Empty : string.Format("SpecTodo_Progress".Resolve(), done, total, (int)ProgressPercent);
    }

    partial void OnFilterChanged(SpecTodoFilter value)
    {
        if (_restoring)
        {
            return;
        }

        _state.Filter = value;
        PersistStateNow();
        RebuildKeepingSelection();
    }

    partial void OnViewModeChanged(SpecTodoViewMode value)
    {
        if (_restoring)
        {
            return;
        }

        _state.ViewMode = value;
        PersistStateNow();
        RebuildKeepingSelection();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_restoring)
        {
            RebuildKeepingSelection();
        }
    }

    partial void OnAutoSaveChanged(bool value)
    {
        if (_restoring)
        {
            return;
        }

        _state.AutoSave = value;
        PersistStateNow();
        if (value && HasPendingChanges)
        {
            Track(SaveCoreAsync());
        }
    }

    partial void OnShowSpecFilesChanged(bool value)
    {
        if (!_restoring)
        {
            _state.ShowSpecFiles = value;
            PersistStateNow();
        }
    }

    partial void OnShowDocumentChanged(bool value)
    {
        if (!_restoring)
        {
            _state.ShowDocument = value;
            PersistStateNow();
        }
    }

    partial void OnDocumentAsSourceChanged(bool value)
    {
        if (!_restoring)
        {
            _state.DocumentAsSource = value;
            PersistStateNow();
        }
    }

    partial void OnSelectedItemChanged(SpecTodoItemViewModel? value)
    {
        SelectedSourceLine = value is { CanLocate: true, Item: { } item } ? item.SourceLine : -1;
        if (!_rebuilding)
        {
            NotifyCommands();
        }
    }

    // ---------------------------------------------------------------- expansion (R3.8)

    private void OnRowExpandedChanged(SpecTodoItemViewModel row, bool expanded)
    {
        if (expanded)
        {
            _collapsed.Remove(row.Key);
        }
        else
        {
            _collapsed.Add(row.Key);
        }

        SaveCollapsedKeys();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void ExpandAll()
    {
        _collapsed.Clear();
        foreach (var row in RootItems.SelectMany(r => r.SelfAndDescendants()).Where(r => r.HasChildren))
        {
            row.SetExpandedSilently(true);
        }

        SaveCollapsedKeys();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void CollapseAll()
    {
        foreach (var row in RootItems.SelectMany(r => r.SelfAndDescendants()).Where(r => r.HasChildren))
        {
            _collapsed.Add(row.Key);
            row.SetExpandedSilently(false);
        }

        SaveCollapsedKeys();
    }

    private string CollapsedPrefix => (_specPath ?? string.Empty) + "|";

    private void LoadCollapsedKeys()
    {
        _collapsed.Clear();
        var prefix = CollapsedPrefix;
        foreach (var key in _state.CollapsedKeys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
        {
            _collapsed.Add(key[prefix.Length..]);
        }
    }

    private void SaveCollapsedKeys()
    {
        if (_specPath is null)
        {
            return;
        }

        var prefix = CollapsedPrefix;
        _state.CollapsedKeys.RemoveAll(k => k.StartsWith(prefix, StringComparison.Ordinal));
        _state.CollapsedKeys.AddRange(_collapsed.Order(StringComparer.Ordinal).Select(k => prefix + k));

        // Expansion toggles come in bursts; write once they settle.
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    // ---------------------------------------------------------------- checking (R4)

    private void Toggle(SpecTodoItemViewModel row)
    {
        if (row.Item is { } item)
        {
            var done = item.Status != SpecItemStatus.Done;
            Apply(e => e.SetChecked(item, done));
        }
    }

    [RelayCommand]
    private void ToggleChecked(SpecTodoItemViewModel? row)
    {
        row ??= SelectedItem;
        if (row is not null)
        {
            Toggle(row);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MarkDone() => Apply(e => e.SetChecked(SelectedItem!.Item!, true));

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MarkNotDone() => Apply(e => e.SetChecked(SelectedItem!.Item!, false));

    // ---------------------------------------------------------------- editing (R5)

    private void Apply(Func<SpecEditor, bool> op, SpecItem? select = null)
    {
        if (_editor is null || !op(_editor))
        {
            return;
        }

        RebuildRows(select ?? SelectedItem?.Item, null);
        UpdatePendingState();
        if (AutoSave)
        {
            Track(SaveCoreAsync());
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void AddItem()
    {
        var anchor = SelectedItem?.Item;
        var kind = anchor?.Kind
            ?? (_document!.Root.ChildItems.Any(i => i.IsHeading) ? SpecItemKind.Section : SpecItemKind.Task);
        Editor = new SpecTodoItemEditorViewModel(
            SpecTodoEditorMode.AddSibling,
            string.Empty,
            kind,
            asHeading: anchor?.IsHeading ?? false,
            canChooseHeading: false,
            commit: ed =>
            {
                SpecItem? created = null;
                Apply(e => (created = e.AddSibling(anchor, ed.Title, ed.Kind)) is not null, () => created);
                Editor = null;
                return true;
            },
            cancel: CloseEditor);
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void AddChild()
    {
        var parent = SelectedItem!.Item!;
        var canChooseHeading = SpecEditor.CanAddChildAsHeading(parent);
        Editor = new SpecTodoItemEditorViewModel(
            SpecTodoEditorMode.AddChild,
            string.Empty,
            parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task,
            asHeading: false,
            canChooseHeading,
            commit: ed =>
            {
                SpecItem? created = null;
                Apply(e => (created = e.AddChild(parent, ed.Title, ed.Kind, ed.AsHeading && canChooseHeading)) is not null, () => created);
                Editor = null;
                return true;
            },
            cancel: CloseEditor);
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void EditItem()
    {
        var item = SelectedItem!.Item!;
        Editor = new SpecTodoItemEditorViewModel(
            SpecTodoEditorMode.Edit,
            item.Title,
            item.Kind,
            asHeading: item.IsHeading,
            canChooseHeading: false,
            commit: ed =>
            {
                // Non-short-circuit: both may apply.
                Apply(e => e.Rename(item, ed.Title) | e.SetKind(item, ed.Kind), item);
                Editor = null;
                return true;
            },
            cancel: CloseEditor);
    }

    private void Apply(Func<SpecEditor, bool> op, Func<SpecItem?> select)
    {
        if (_editor is null || !op(_editor))
        {
            return;
        }

        RebuildRows(select(), null);
        UpdatePendingState();
        if (AutoSave)
        {
            Track(SaveCoreAsync());
        }
    }

    private void CloseEditor() => Editor = null;

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private async Task DeleteAsync()
    {
        var item = SelectedItem!.Item!;
        var below = item.Descendants().Count(d => !ReferenceEquals(d, item));
        var message = below == 0
            ? string.Format("SpecTodo_DeleteMessage".Resolve(), item.Title)
            : string.Format("SpecTodo_DeleteMessageWithChildren".Resolve(), item.Title, below);
        if (!await _dialogService.ConfirmAsync("SpecTodo_DeleteTitle".Resolve(), message, "SpecTodo_Delete".Resolve(), "SpecTodo_Cancel".Resolve()))
        {
            return;
        }

        // Select a neighbour so keyboard deletion can continue down the list.
        var siblings = (item.Parent ?? _document!.Root).ChildItems.ToList();
        var index = siblings.IndexOf(item);
        var neighbour = index + 1 < siblings.Count ? siblings[index + 1]
            : index > 0 ? siblings[index - 1]
            : item.Parent?.Parent is not null ? item.Parent : null;

        Apply(e =>
        {
            e.Delete(item);
            return true;
        }, neighbour);
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Apply(e => e.Move(SelectedItem!.Item!, up: true));

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Apply(e => e.Move(SelectedItem!.Item!, up: false));

    [RelayCommand(CanExecute = nameof(CanIndent))]
    private void Indent() => Apply(e => e.Indent(SelectedItem!.Item!));

    [RelayCommand(CanExecute = nameof(CanOutdent))]
    private void Outdent() => Apply(e => e.Outdent(SelectedItem!.Item!));

    private bool CanUseDocument() => _editor is not null;

    private bool HasSelectedItem() => _editor is not null && SelectedItem?.Item is not null;

    private bool CanMoveUp() => HasSelectedItem() && _editor!.CanMove(SelectedItem!.Item!, up: true);

    private bool CanMoveDown() => HasSelectedItem() && _editor!.CanMove(SelectedItem!.Item!, up: false);

    private bool CanIndent() => HasSelectedItem() && _editor!.CanIndent(SelectedItem!.Item!);

    private bool CanOutdent() => HasSelectedItem() && _editor!.CanOutdent(SelectedItem!.Item!);

    // ---------------------------------------------------------------- saving (R6, R7.3)

    private void UpdatePendingState()
    {
        // Compared by text so toggling an item back and forth leaves nothing pending.
        var text = _document is null || _snapshot is null ? string.Empty
            : _document.IsModified ? SpecSerializer.Serialize(_document)
            : _snapshot.Text;
        HasPendingChanges = _document is not null && _snapshot is not null
            && _document.IsModified
            && text != _snapshot.Text;
        UpdateDocument(text);
        OnPropertyChanged(nameof(CanUndoSave));
        NotifyCommands();
    }

    private bool CanSave() => HasPendingChanges && !_isSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => SaveCoreAsync();

    // Returns true when the document is on disk afterwards.
    internal async Task<bool> SaveCoreAsync()
    {
        if (_isSaving)
        {
            _saveAgain = true; // an auto-save of a later edit; runs once this one finishes
            return false;
        }

        _isSaving = true;
        NotifyCommands();
        try
        {
            bool saved;
            do
            {
                _saveAgain = false;
                saved = await SaveOnceAsync();
            }
            while (saved && _saveAgain);

            return saved;
        }
        finally
        {
            _isSaving = false;
            OnPropertyChanged(nameof(CanUndoSave));
            NotifyCommands();
        }
    }

    private async Task<bool> SaveOnceAsync()
    {
        if (_document is null || _snapshot is null || _specPath is null)
        {
            return false;
        }

        var text = SpecSerializer.Serialize(_document);
        if (text == _snapshot.Text)
        {
            return true;
        }

        var before = _snapshot;
        SpecFileSnapshot written;
        try
        {
            try
            {
                written = await _fileService.WriteAsync(before, text);
            }
            catch (SpecFileConflictException conflict)
            {
                // R7.2 / R7.3: never overwrite an external change silently.
                ExternalChangePending = true;
                SetStatus("SpecTodo_ExternalChange".Resolve(), NotificationSeverity.Warning);
                var overwrite = await _dialogService.ConfirmAsync(
                    "SpecTodo_ConflictTitle".Resolve(),
                    "SpecTodo_ConflictMessage".Resolve(),
                    "SpecTodo_Overwrite".Resolve(),
                    "SpecTodo_Cancel".Resolve());
                if (!overwrite)
                {
                    return false;
                }

                before = conflict.Current;
                written = await _fileService.WriteAsync(before, text);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // R6.7: keep the pending changes.
            _logger.LogError(ex, "Failed to save spec {Path}.", _specPath);
            SetStatus(string.Format("SpecTodo_SaveError".Resolve(), ex.Message), NotificationSeverity.Error);
            return false;
        }

        if (_saveAgain)
        {
            // Another edit arrived during the write: keep the document (and its newer edits),
            // move the baseline to what was written.
            _snapshot = written;
            UpdatePendingState();
        }
        else
        {
            ApplySnapshot(written, SelectedItem?.Key);
        }

        _undoText = before.Text;
        SetStatus("SpecTodo_Saved".Resolve(), NotificationSeverity.Success);
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task RevertAsync() => ReloadFromDiskAsync();

    private bool CanReload() => _specPath is not null && !_isSaving;

    [RelayCommand(CanExecute = nameof(CanReload))]
    private async Task ReloadAsync()
    {
        if (HasPendingChanges && !await ConfirmDiscardAsync())
        {
            return;
        }

        await ReloadFromDiskAsync();
    }

    // The external-change InfoBar's "Reload (discard mine)" (R7.2): already a confirmation.
    [RelayCommand(CanExecute = nameof(CanReload))]
    private Task ReloadDiscardMineAsync() => ReloadFromDiskAsync();

    [RelayCommand]
    private void KeepMine()
    {
        // The next Save hits the conflict check and asks before overwriting (R7.2).
        ExternalChangePending = false;
        ClearStatus();
    }

    private async Task ReloadFromDiskAsync()
    {
        if (_specPath is { } path)
        {
            var hadPending = HasPendingChanges;
            await OpenSpecAsync(path, SelectedItem?.Key);
            if (hadPending && !HasPendingChanges)
            {
                SetStatus("SpecTodo_Discarded".Resolve(), NotificationSeverity.Informational);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndoSave))]
    private async Task UndoSaveAsync()
    {
        if (_undoText is null || _snapshot is null)
        {
            return;
        }

        try
        {
            var written = await _fileService.WriteAsync(_snapshot, _undoText);
            _undoText = null;
            ApplySnapshot(written, SelectedItem?.Key);
            SetStatus("SpecTodo_SaveUndone".Resolve(), NotificationSeverity.Success);
        }
        catch (SpecFileConflictException)
        {
            _undoText = null;
            SetStatus("SpecTodo_UndoConflict".Resolve(), NotificationSeverity.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to undo the last save of {Path}.", _specPath);
            SetStatus(string.Format("SpecTodo_SaveError".Resolve(), ex.Message), NotificationSeverity.Error);
        }
        finally
        {
            OnPropertyChanged(nameof(CanUndoSave));
            NotifyCommands();
        }
    }

    private Task<bool> ConfirmDiscardAsync() =>
        _dialogService.ConfirmAsync(
            "SpecTodo_DiscardTitle".Resolve(),
            string.Format("SpecTodo_DiscardMessage".Resolve(), Path.GetFileName(_specPath)),
            "SpecTodo_Discard".Resolve(),
            "SpecTodo_Cancel".Resolve());

    // ---------------------------------------------------------------- picker & Explorer (R2.2, R2.5, R3.9)

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var picked = await _filePickerService.PickFilesAsync(BrowseRequest);
        if (picked.Count == 0)
        {
            return;
        }

        var path = picked[0];
        if (!string.IsNullOrWhiteSpace(WorkingDirectoryPath)
            && !AvailableSpecs.Any(o => SamePath(o.FullPath, path))
            && !_state.ExtraSpecPaths.Any(p => SamePath(p, path)))
        {
            _state.ExtraSpecPaths.Add(path);
            PersistStateNow();
        }

        // Setting SelectedSpec opens it (with the discard check).
        SelectedSpec = FindOrAddOption(path);
        await LastOperation;
    }

    [RelayCommand(CanExecute = nameof(CanReload))]
    private void OpenInExplorer() => _navigationService.NavigateTo(typeof(ExplorerViewModel).FullName!, _specPath);

    private bool CanOpenItemInExplorer() => SelectedItem is { CanLocate: true, Item: not null } && _specPath is not null;

    [RelayCommand(CanExecute = nameof(CanOpenItemInExplorer))]
    private void OpenItemInExplorer() =>
        _navigationService.NavigateTo(
            typeof(ExplorerViewModel).FullName!,
            new LspLocation(_specPath!, new LspPosition(SelectedItem!.Item!.SourceLine, 0)));

    // ---------------------------------------------------------------- spec-file tree & document

    private void UpdateDocument(string text)
    {
        if (text == DocumentText)
        {
            return;
        }

        DocumentText = text;
        DocumentBlocks = MarkdownBlockParser.Parse(text);
    }

    partial void OnSpecFileFilterChanged(string value)
    {
        if (!_restoring)
        {
            RebuildSpecTree();
        }
    }

    partial void OnSelectedSpecNodeChanged(SpecFileNodeViewModel? value)
    {
        // Folders only expand; picking a file opens it the same way the old picker did.
        if (!_syncingSpecTree && value?.File is { } file)
        {
            SelectedSpec = file;
        }
    }

    private void RebuildSpecTree()
    {
        var filter = SpecFileFilter.Trim();
        var filtering = filter.Length > 0;
        var folder = SpecFolderPath;

        _syncingSpecTree = true;
        try
        {
            SpecTree.Clear();
            var folders = new Dictionary<string, SpecFileNodeViewModel>(StringComparer.Ordinal);
            var roots = new List<SpecFileNodeViewModel>();
            SpecFileNodeViewModel? other = null;
            var shown = 0;

            foreach (var option in AvailableSpecs)
            {
                if (filtering && !option.DisplayPath.Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                shown++;
                if (string.IsNullOrWhiteSpace(folder) || !IsUnder(option.FullPath, folder))
                {
                    // Browsed files from elsewhere.
                    other ??= SpecFileNodeViewModel.ForFolder("SpecTodo_OtherFiles".Resolve(), "\u0000other", null, OnSpecFolderExpandedChanged);
                    other.Children.Add(SpecFileNodeViewModel.ForFile(option, option.FullPath, other));
                    continue;
                }

                var parts = option.DisplayPath.Split('/');
                SpecFileNodeViewModel? parent = null;
                for (var p = 0; p < parts.Length - 1; p++)
                {
                    var path = string.Join('/', parts, 0, p + 1);
                    if (!folders.TryGetValue(path, out var node))
                    {
                        node = SpecFileNodeViewModel.ForFolder(parts[p], path, parent, OnSpecFolderExpandedChanged);
                        folders[path] = node;
                        (parent?.Children ?? (IList<SpecFileNodeViewModel>)roots).Add(node);
                    }

                    parent = node;
                }

                (parent?.Children ?? (IList<SpecFileNodeViewModel>)roots).Add(SpecFileNodeViewModel.ForFile(option, parts[^1], parent));
            }

            foreach (var node in SortNodes(roots))
            {
                SpecTree.Add(node);
            }

            if (other is not null)
            {
                SpecTree.Add(other);
            }

            foreach (var node in SpecTree.SelectMany(n => n.SelfAndDescendants()).Where(n => n.IsFolder))
            {
                node.SetExpandedSilently(filtering || !_collapsedFolders.Contains(node.Path));
            }

            SpecFileCountText = filtering
                ? string.Format("SpecTodo_SpecFileCountFiltered".Resolve(), shown, AvailableSpecs.Count)
                : AvailableSpecs.Count == 1 ? "SpecTodo_SpecFileCountOne".Resolve()
                : string.Format("SpecTodo_SpecFileCount".Resolve(), AvailableSpecs.Count);
        }
        finally
        {
            _syncingSpecTree = false;
        }

        SyncSpecTreeSelection();
    }

    // Folders first, then files, each alphabetically, at every level.
    private static IEnumerable<SpecFileNodeViewModel> SortNodes(IEnumerable<SpecFileNodeViewModel> nodes)
    {
        var sorted = nodes
            .OrderBy(n => n.IsFile)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var node in sorted.Where(n => n.IsFolder))
        {
            var children = SortNodes(node.Children).ToList();
            node.Children.Clear();
            foreach (var child in children)
            {
                node.Children.Add(child);
            }
        }

        return sorted;
    }

    // Selects the open spec's row, expanding its folders, without reopening it.
    private void SyncSpecTreeSelection()
    {
        var path = SelectedSpec?.FullPath;
        var node = path is null ? null : SpecTree.SelectMany(n => n.SelfAndDescendants()).FirstOrDefault(n => n.IsFile && SamePath(n.Path, path));
        for (var parent = node?.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }

        _syncingSpecTree = true;
        try
        {
            SelectedSpecNode = node;
        }
        finally
        {
            _syncingSpecTree = false;
        }
    }

    private void OnSpecFolderExpandedChanged(SpecFileNodeViewModel node, bool expanded)
    {
        if (expanded)
        {
            _collapsedFolders.Remove(node.Path);
        }
        else
        {
            _collapsedFolders.Add(node.Path);
        }
    }

    // ---------------------------------------------------------------- settings

    private async Task EnsureWorkspacesLoadedAsync()
    {
        if (_workspaces is not null)
        {
            return;
        }

        try
        {
            _workspaces = await _localSettingsService.ReadSettingAsync<Dictionary<string, SpecTodoWorkspaceState>>(SpecTodoSettingsKeys.Workspaces);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogError(ex, "Failed to load Spec ToDo settings.");
        }

        _workspaces ??= new Dictionary<string, SpecTodoWorkspaceState>();
    }

    private SpecTodoWorkspaceState GetOrCreateState(string workingDirectory)
    {
        var key = NormalizePath(workingDirectory);
        if (!_workspaces!.TryGetValue(key, out var state))
        {
            state = new SpecTodoWorkspaceState();
            _workspaces[key] = state;
        }

        return state;
    }

    private void PersistStateNow()
    {
        _settingsSaveTimer.Stop();
        Track(SaveSettingsAsync());
    }

    private void OnSettingsSaveTimerTick()
    {
        _settingsSaveTimer.Stop();
        Track(SaveSettingsAsync());
    }

    private async Task SaveSettingsAsync()
    {
        if (_workspaces is null || string.IsNullOrWhiteSpace(WorkingDirectoryPath))
        {
            return;
        }

        try
        {
            await _localSettingsService.SaveSettingAsync(SpecTodoSettingsKeys.Workspaces, _workspaces);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to save Spec ToDo settings.");
        }
    }

    // ---------------------------------------------------------------- helpers

    private SpecFileOption FindOrAddOption(string path)
    {
        var option = AvailableSpecs.FirstOrDefault(o => SamePath(o.FullPath, path));
        if (option is null)
        {
            option = new SpecFileOption(path, DisplayPathFor(path));
            AvailableSpecs.Add(option);
            RebuildSpecTree();
        }

        return option;
    }

    private void SetSelectedSpecSilently(SpecFileOption? option)
    {
        _restoring = true;
        try
        {
            SelectedSpec = option;
        }
        finally
        {
            _restoring = false;
        }
    }

    // Relative to the spec folder when the file is inside it.
    private string DisplayPathFor(string path)
    {
        if (string.IsNullOrWhiteSpace(SpecFolderPath))
        {
            return path;
        }

        var relative = Path.GetRelativePath(SpecFolderPath, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? path
            : relative.Replace('\\', '/');
    }

    private static string NormalizePath(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var relative = Path.GetRelativePath(NormalizePath(folder), NormalizePath(path));
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    private static bool SamePath(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b);
        }

        return string.Equals(
            NormalizePath(a),
            NormalizePath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private void SetStatus(string message, NotificationSeverity severity)
    {
        StatusMessage = message;
        StatusSeverity = severity;
    }

    private void ClearStatus()
    {
        StatusMessage = string.Empty;
        StatusSeverity = NotificationSeverity.Informational;
    }

    private void Track(Task task)
    {
        LastOperation = task;
        _ = task.ContinueWith(
            t => _logger.LogError(t.Exception, "Spec ToDo operation failed."),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    private void NotifyCommands()
    {
        IRelayCommand[] commands =
        [
            SaveCommand, RevertCommand, ReloadCommand, ReloadDiscardMineCommand, UndoSaveCommand,
            MarkDoneCommand, MarkNotDoneCommand, AddItemCommand, AddChildCommand, EditItemCommand,
            DeleteCommand, MoveUpCommand, MoveDownCommand, IndentCommand, OutdentCommand,
            ExpandAllCommand, CollapseAllCommand, OpenInExplorerCommand, OpenItemInExplorerCommand,
            UseWorkingDirectoryFolderCommand,
        ];
        foreach (var command in commands)
        {
            command.NotifyCanExecuteChanged();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workingDirectoryContext.Changed -= OnWorkingDirectoryChanged;
        _watcher.Changed -= OnWatcherChanged;
        _watcher.Deleted -= OnWatcherDeleted;
        _watcher.Renamed -= OnWatcherRenamed;
        _watcher.Dispose();
        _externalChangeTimer.Stop();
        _settingsSaveTimer.Stop();
        GC.SuppressFinalize(this);
    }
}

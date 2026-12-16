using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.SpecTodo;

namespace Paarde.Presentation.ViewModels;

// The Spec ToDo page (specs/spec-todo): a Markdown spec shown as an editable checklist, written
// back losslessly through Paarde.Core.SpecTodo. A DI singleton like TerminalViewModel so pending
// changes and the file watcher survive navigating away and back.
//
// This class owns the open file: which spec is open, reading, saving, undo, and changes made on
// disk (R6, R7), plus the working directory and the page's remembered settings. Its panes are
// their own view models: Files (the spec-file tree) and Checklist (the rows and item commands).
// SpecDocumentSession holds the file's snapshot and parsed document.
public partial class SpecTodoViewModel : ObservableObject, INavigationAware, IConfirmNavigationAway, IDisposable, ISpecTodoFilesHost
{
    internal static readonly TimeSpan ExternalChangeDebounce = TimeSpan.FromMilliseconds(300);
    internal static readonly TimeSpan SettingsSaveDebounce = TimeSpan.FromMilliseconds(500);

    private readonly ISpecFileService _fileService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IWorkingDirectoryContext _workingDirectoryContext;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger<SpecTodoViewModel> _logger;
    private readonly SpecFileMonitor _monitor;
    private readonly SpecTodoSettings _settings;
    private readonly SpecDocumentSession _session;

    // True while state is being copied into properties, so their change handlers don't write it back.
    private bool _restoring;
    private bool _isSaving;
    private bool _saveAgain;
    private bool _disposed;

    [ObservableProperty]
    private string workingDirectoryPath = string.Empty;

    [ObservableProperty]
    private SpecFileOption? selectedSpec;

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
    [NotifyPropertyChangedFor(nameof(HasDocument), nameof(IsDocumentPaneVisible))]
    private bool isLoaded;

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

    private readonly bool _opensLastSpec;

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
        ILogger<SpecTodoViewModel>? logger = null,
        Microsoft.Extensions.Options.IOptions<LocalSettingsOptions>? options = null)
    {
        _opensLastSpec = options is null || options.Value.ReopenLastProject;
        _fileService = fileService;
        _localSettingsService = localSettingsService;
        _workingDirectoryContext = workingDirectoryContext;
        _dialogService = dialogService;
        _navigationService = navigationService;
        _uiDispatcher = uiDispatcher;
        _logger = logger ?? NullLogger<SpecTodoViewModel>.Instance;
        _session = new SpecDocumentSession(fileService);
        _monitor = new SpecFileMonitor(watcherFactory(), uiDispatcher, ExternalChangeDebounce, _logger, () => Track(CheckExternalChangeAsync()), OnSpecDeleted, OnSpecRenamed);
        _settings = new SpecTodoSettings(new SpecTodoWorkspaceStore(localSettingsService, _logger), uiDispatcher, SettingsSaveDebounce, Track);
        Files = new SpecTodoFilesViewModel(filePickerService, folderPickerService, _logger, this);
        Checklist = new SpecTodoChecklistViewModel(dialogService, OnChecklistEdited, _settings.SaveNow, _settings.SaveSoon, OpenItemInExplorerCommand.NotifyCanExecuteChanged);
        _workingDirectoryContext.Changed += OnWorkingDirectoryChanged;
    }

    public SpecTodoFilesViewModel Files { get; }

    public SpecTodoChecklistViewModel Checklist { get; }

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

    // The last asynchronous operation started from a synchronous entry point (navigation, a
    // working-directory change, a selection change), so tests can await it.
    internal Task LastOperation { get; private set; } = Task.CompletedTask;

    public string PageTitle => HasPendingChanges ? "ToDo •" : "ToDo";

    public bool HasUnsavedChanges => HasPendingChanges && !AutoSave;

    public bool HasDocument => IsLoaded;

    public bool HasEmptyState => EmptyStateMessage.Length > 0;

    public bool CanUndoSave => _session.UndoText is not null && !HasPendingChanges && !_isSaving;

    public string? OpenSpecPath => _session.Path;

    string? ISpecTodoFilesHost.SelectedSpecPath => SelectedSpec?.FullPath;

    // Setting SelectedSpec opens the file (with the discard check).
    Task ISpecTodoFilesHost.OpenFileAsync(SpecFileOption file)
    {
        SelectedSpec = file;
        return LastOperation;
    }

    void ISpecTodoFilesHost.SaveSettings() => _settings.SaveNow();

    // ---------------------------------------------------------------- navigation (R1, R2.3)

    public void OnNavigatedTo(object parameter) => Track(RefreshAsync());

    // The shell's "Discard unsaved edits?" dialog (IConfirmNavigationAway) has already been
    // answered with "Leave without saving" when this runs with pending changes, so discard them
    // to match what the dialog said. With auto-save on there is nothing to discard.
    public void OnNavigatedFrom()
    {
        if (HasUnsavedChanges && _session.Snapshot is { } snapshot)
        {
            ApplySnapshot(snapshot, Checklist.SelectedItem?.Key);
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

        if (_settings.IsLoaded && SpecPaths.Same(workingDirectory, WorkingDirectoryPath) && (_session.Path is not null || Files.HasCustomSpecFolder))
        {
            await RefreshAvailableSpecsAsync();
            return;
        }

        await SwitchWorkingDirectoryAsync(workingDirectory);
    }

    private void OnWorkingDirectoryChanged(string path) =>
        _uiDispatcher.Post(() =>
        {
            if (!SpecPaths.Same(path, WorkingDirectoryPath) || !_settings.IsLoaded)
            {
                Track(SwitchWorkingDirectoryAsync(path));
            }
        });

    private async Task SwitchWorkingDirectoryAsync(string workingDirectory)
    {
        if (HasUnsavedChanges && _session.Document is not null)
        {
            var save = await _dialogService.ConfirmAsync(
                "SpecTodo_SwitchTitle".Resolve(),
                string.Format("SpecTodo_SwitchMessage".Resolve(), Path.GetFileName(_session.Path)),
                "SpecTodo_Save".Resolve(),
                "SpecTodo_Discard".Resolve());
            if (save)
            {
                await SaveCoreAsync();
            }
        }

        await _settings.SwitchToAsync(workingDirectory);
        WorkingDirectoryPath = workingDirectory;
        var state = _settings.State;

        _restoring = true;
        try
        {
            AutoSave = state.AutoSave;
            ShowSpecFiles = state.ShowSpecFiles;
            ShowDocument = state.ShowDocument;
            DocumentAsSource = state.DocumentAsSource;
        }
        finally
        {
            _restoring = false;
        }

        Checklist.Restore(state);
        CloseSpec();
        Files.Reset(state, workingDirectory);

        if (!Files.SpecFolderExists)
        {
            Files.Clear();
            SetSelectedSpecSilently(null);
            EmptyStateMessage = "SpecTodo_NoWorkingDirectory".Resolve();
            return;
        }

        await RefreshAvailableSpecsAsync();

        // Opening a project opens no spec unless ReopenLastProject is set (SpecStepViewModel's
        // _opensLastSpec says why); the Git step, cost records and undo act on the open spec.
        var remembered = _opensLastSpec && state.SpecPath is { } p && File.Exists(p) ? Files.FindOrAdd(p) : null;
        var target = remembered ?? (_opensLastSpec ? Files.AvailableSpecs.FirstOrDefault() : null);
        if (target is null)
        {
            SetSelectedSpecSilently(null);
            EmptyStateMessage = (Files.AvailableSpecs.Count == 0 ? "SpecTodo_NoSpecs" : "SpecTodo_PickSpec").Resolve();
            return;
        }

        SetSelectedSpecSilently(target);
        await OpenSpecAsync(target.FullPath, selectKey: null);
    }

    // The files pane's "Choose Folder…" / "Use Working Directory".
    async Task ISpecTodoFilesHost.SetSpecFolderAsync(string? folder)
    {
        Files.UseFolder(folder);
        _settings.SaveNow();
        await RefreshAvailableSpecsAsync();

        // Keep the open spec when it is in the new folder; otherwise open the folder's best spec.
        var specFolder = Files.SpecFolderPath;
        if (_session.Path is not null && SpecPaths.IsUnder(_session.Path, specFolder))
        {
            return;
        }

        var target = Files.AvailableSpecs.FirstOrDefault(o => SpecPaths.IsUnder(o.FullPath, specFolder));
        if (target is null)
        {
            if (_session.Path is null)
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
        var selected = SelectedSpec?.FullPath;
        if (await Files.RefreshAsync())
        {
            SetSelectedSpecSilently(Files.Find(selected));
        }
    }

    partial void OnSelectedSpecChanged(SpecFileOption? oldValue, SpecFileOption? newValue)
    {
        Files.SyncSelection();
        if (_restoring || newValue is null || SpecPaths.Same(newValue.FullPath, _session.Path))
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
            if (!SpecPaths.Same(path, _session.Path))
            {
                CloseSpec();
                EmptyStateMessage = string.Format("SpecTodo_ReadError".Resolve(), ex.Message);
            }

            return;
        }

        if (_session.Open(path, snapshot))
        {
            Checklist.UseSpec(path);
            ClearStatus();
        }

        EmptyStateMessage = string.Empty;
        ShowLoaded(selectKey);

        _settings.State.SpecPath = path;
        _settings.SaveNow();

        _monitor.Watch(path);
    }

    // Replaces the document with snapshot's text, dropping unsaved edits.
    private void ApplySnapshot(SpecFileSnapshot snapshot, string? selectKey)
    {
        _session.Load(snapshot);
        ShowLoaded(selectKey);
    }

    private void ShowLoaded(string? selectKey)
    {
        ExternalChangePending = false;
        SpecMissing = false;
        IsLoaded = true;
        Checklist.Attach(_session.Document, _session.Editor, selectKey);
        UpdatePendingState();
    }

    private void CloseSpec()
    {
        _monitor.Stop();
        _session.Close();
        ExternalChangePending = false;
        SpecMissing = false;
        IsLoaded = false;
        Checklist.UseSpec(null);
        Checklist.Attach(null, null, null);
        UpdatePendingState();
        ClearStatus();
    }

    private void OnSpecDeleted()
    {
        if (_session.Path is { } path)
        {
            SpecMissing = true;
            SetStatus(string.Format("SpecTodo_Deleted".Resolve(), Path.GetFileName(path)), NotificationSeverity.Warning);
        }
    }

    private void OnSpecRenamed(string newPath)
    {
        if (_session.Path is not { } path)
        {
            return;
        }

        SpecMissing = true;
        SetStatus(string.Format("SpecTodo_Renamed".Resolve(), Path.GetFileName(path), Files.Display(newPath)), NotificationSeverity.Warning);

        // Offer the new name in the picker (R7.5) without opening it: pending changes stay.
        if (File.Exists(newPath))
        {
            Files.FindOrAdd(newPath);
        }
    }

    // R7.1 / R7.2: our own writes come back as the snapshot's text and are ignored.
    internal async Task CheckExternalChangeAsync()
    {
        if (_session.Path is not { } path || _session.Snapshot is null)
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

        if (!SpecPaths.Same(path, _session.Path) || _session.Snapshot is null)
        {
            return;
        }

        if (SpecMissing)
        {
            SpecMissing = false;
            ClearStatus();
        }

        if (!_session.ChangedOnDisk(current))
        {
            return;
        }

        if (!HasPendingChanges && !_isSaving)
        {
            ApplySnapshot(current, Checklist.SelectedItem?.Key);
            _session.ForgetUndo();
            OnPropertyChanged(nameof(CanUndoSave));
            SetStatus("SpecTodo_ReloadedExternal".Resolve(), NotificationSeverity.Informational);
        }
        else
        {
            ExternalChangePending = true;
            SetStatus("SpecTodo_ExternalChange".Resolve(), NotificationSeverity.Warning);
        }
    }

    // ---------------------------------------------------------------- page settings

    partial void OnAutoSaveChanged(bool value)
    {
        if (_restoring)
        {
            return;
        }

        _settings.State.AutoSave = value;
        _settings.SaveNow();
        if (value && HasPendingChanges)
        {
            Track(SaveCoreAsync());
        }
    }

    partial void OnShowSpecFilesChanged(bool value) => Remember(s => s.ShowSpecFiles = value);

    partial void OnShowDocumentChanged(bool value) => Remember(s => s.ShowDocument = value);

    partial void OnDocumentAsSourceChanged(bool value) => Remember(s => s.DocumentAsSource = value);

    private void Remember(Action<SpecTodoWorkspaceState> set)
    {
        if (!_restoring)
        {
            set(_settings.State);
            _settings.SaveNow();
        }
    }

    private void OnChecklistEdited()
    {
        UpdatePendingState();
        if (AutoSave)
        {
            Track(SaveCoreAsync());
        }
    }

    // ---------------------------------------------------------------- saving (R6, R7.3)

    private void UpdatePendingState()
    {
        var text = _session.CurrentText;
        HasPendingChanges = _session.IsPending(text);
        if (text != DocumentText)
        {
            DocumentText = text;
            DocumentBlocks = MarkdownBlockParser.Parse(text);
        }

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
        SpecWriteOutcome outcome;
        try
        {
            outcome = await _session.WriteAsync(ConfirmOverwriteAsync, () => _saveAgain);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // R6.7: keep the pending changes.
            _logger.LogError(ex, "Failed to save spec {Path}.", _session.Path);
            SetStatus(string.Format("SpecTodo_SaveError".Resolve(), ex.Message), NotificationSeverity.Error);
            return false;
        }

        if (outcome != SpecWriteOutcome.Written)
        {
            return outcome == SpecWriteOutcome.Unchanged;
        }

        if (_saveAgain)
        {
            // Another edit arrived during the write: the session kept the document (and its newer
            // edits) and moved the baseline to what was written.
            UpdatePendingState();
        }
        else
        {
            ShowLoaded(Checklist.SelectedItem?.Key);
        }

        SetStatus("SpecTodo_Saved".Resolve(), NotificationSeverity.Success);
        return true;
    }

    // R7.2 / R7.3: never overwrite an external change silently.
    private Task<bool> ConfirmOverwriteAsync()
    {
        ExternalChangePending = true;
        SetStatus("SpecTodo_ExternalChange".Resolve(), NotificationSeverity.Warning);
        return _dialogService.ConfirmAsync(
            "SpecTodo_ConflictTitle".Resolve(),
            "SpecTodo_ConflictMessage".Resolve(),
            "SpecTodo_Overwrite".Resolve(),
            "SpecTodo_Cancel".Resolve());
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task RevertAsync() => ReloadFromDiskAsync();

    private bool CanReload() => _session.Path is not null && !_isSaving;

    [RelayCommand(CanExecute = nameof(CanReload))]
    private async Task ReloadAsync()
    {
        if (!HasPendingChanges || await ConfirmDiscardAsync())
        {
            await ReloadFromDiskAsync();
        }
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
        if (_session.Path is { } path)
        {
            var hadPending = HasPendingChanges;
            await OpenSpecAsync(path, Checklist.SelectedItem?.Key);
            if (hadPending && !HasPendingChanges)
            {
                SetStatus("SpecTodo_Discarded".Resolve(), NotificationSeverity.Informational);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndoSave))]
    private async Task UndoSaveAsync()
    {
        try
        {
            if (await _session.UndoSaveAsync())
            {
                ShowLoaded(Checklist.SelectedItem?.Key);
                SetStatus("SpecTodo_SaveUndone".Resolve(), NotificationSeverity.Success);
            }
        }
        catch (SpecFileConflictException)
        {
            SetStatus("SpecTodo_UndoConflict".Resolve(), NotificationSeverity.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to undo the last save of {Path}.", _session.Path);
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
            string.Format("SpecTodo_DiscardMessage".Resolve(), Path.GetFileName(_session.Path)),
            "SpecTodo_Discard".Resolve(),
            "SpecTodo_Cancel".Resolve());

    // ---------------------------------------------------------------- Explorer (R2.5, R3.9)

    [RelayCommand(CanExecute = nameof(CanReload))]
    private void OpenInExplorer() => _navigationService.NavigateTo(typeof(ExplorerViewModel).FullName!, _session.Path);

    private bool CanOpenItemInExplorer() => Checklist.SelectedItem is { CanLocate: true, Item: not null } && _session.Path is not null;

    [RelayCommand(CanExecute = nameof(CanOpenItemInExplorer))]
    private void OpenItemInExplorer() =>
        _navigationService.NavigateTo(
            typeof(ExplorerViewModel).FullName!,
            new LspLocation(_session.Path!, new LspPosition(Checklist.SelectedItem!.Item!.SourceLine, 0)));

    // ---------------------------------------------------------------- helpers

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

    private void SetStatus(string message, NotificationSeverity severity)
    {
        StatusMessage = message;
        StatusSeverity = severity;
    }

    private void ClearStatus() => SetStatus(string.Empty, NotificationSeverity.Informational);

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
            OpenInExplorerCommand, OpenItemInExplorerCommand,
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
        _monitor.Dispose();
        _settings.Stop();
        GC.SuppressFinalize(this);
    }
}

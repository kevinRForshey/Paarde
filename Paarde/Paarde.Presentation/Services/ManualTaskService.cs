using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Services;

// specs/code-mode T20 (R9.1-R9.9), design §7 "Edit a task's code by hand". One task at a time,
// saved per project folder until Mark done or Stop. The working tree is snapshotted at the start, so
// whatever changed since (hand edits and Code-session applies alike, R9.9) is what the task changed.
public sealed partial class ManualTaskService : ObservableObject
{
    private readonly IWorkingDirectoryContext _folder;
    private readonly IWorkModeService _workMode;
    private readonly IWorkingTreeSnapshot _snapshot;
    private readonly ITraceStore _trace;
    private readonly IFlowSpecSource _spec;
    private readonly IDialogService _dialogs;
    private readonly ILocalSettingsService _settings;
    private readonly AgentSessions _sessions;
    private readonly IWorkbenchDocuments? _documents;
    private readonly INavigationService? _navigation;
    private readonly ISpecStepNavigator? _navigator;
    private readonly ILogger<ManualTaskService> _logger;
    private readonly TimeProvider _time;
    private IReadOnlyList<string>? _reviewedFiles;
    private int _generation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActive))]
    private ManualTask? active;

    public ManualTaskService(
        IWorkingDirectoryContext folder,
        IWorkModeService workMode,
        IWorkingTreeSnapshot snapshot,
        ITraceStore trace,
        IFlowSpecSource spec,
        IDialogService dialogs,
        ILocalSettingsService settings,
        AgentSessions sessions,
        IWorkbenchDocuments? documents = null,
        INavigationService? navigation = null,
        ISpecStepNavigator? navigator = null,
        ILogger<ManualTaskService>? logger = null,
        TimeProvider? time = null)
    {
        _folder = folder;
        _workMode = workMode;
        _snapshot = snapshot;
        _trace = trace;
        _spec = spec;
        _dialogs = dialogs;
        _settings = settings;
        _sessions = sessions;
        _documents = documents;
        _navigation = navigation;
        _navigator = navigator;
        _logger = logger ?? NullLogger<ManualTaskService>.Instance;
        _time = time ?? TimeProvider.System;

        // R9.8: each project reloads its own hand edit.
        folder.Changed += path => _ = LoadForFolderAsync(path);
        Loaded = LoadForFolderAsync(folder.CurrentPath);
    }

    public bool IsActive => Active is not null;

    // The first load, started by the constructor (tests wait on it).
    public Task Loaded { get; }

    // While a review for Mark done is open (R9.6.1).
    public bool IsAwaitingReview => _reviewedFiles is not null;

    private string Root => _folder.CurrentPath;

    public async Task LoadForFolderAsync(string? folder)
    {
        var generation = ++_generation;
        _reviewedFiles = null;
        if (string.IsNullOrWhiteSpace(folder))
        {
            Active = null;
            return;
        }

        var saved = await ReadAllAsync();
        if (generation == _generation)
        {
            Active = saved.TryGetValue(WorkModeService.FolderKey(folder), out var task) ? task : null;
        }
    }

    // R9.1 (design §7 "UI hooks"): an open task of an approved task list, with no Spec agent run
    // going. Returns the task, or null when Edit code by hand is off for it.
    public BuildTask? FindEditable(string? taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId) || _sessions.Spec.Prompt.IsRunning ||
            _spec.GetBuildContext() is not { Gate.CanBuild: true } context)
        {
            return null;
        }

        return context.OpenTasks.FirstOrDefault(t => string.Equals(t.Id, taskId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // R9.1: the command palette offers the task Build would do next (the Build step's selection).
    public BuildTask? NextEditable() =>
        _spec.GetBuildContext()?.OpenTasks.FirstOrDefault(t => !string.IsNullOrEmpty(t.Id)) is { } next ? FindEditable(next.Id) : null;

    public async Task<bool> EditByHandAsync(string? taskId) =>
        FindEditable(taskId) is { } task && await StartAsync(task);

    // R9.1, R9.2, R9.4: snapshot, save, switch to Code mode and open the task's files.
    public async Task<bool> StartAsync(BuildTask task)
    {
        var specFolder = _spec.GetBuildContext()?.Spec.FolderPath;
        if (string.IsNullOrWhiteSpace(Root) || specFolder is null || string.IsNullOrWhiteSpace(task.Id))
        {
            return false;
        }

        if (Active is { } current && !SameTask(current, specFolder, task.Id) && GetChangedFiles().Count > 0 &&
            !await _dialogs.ConfirmAsync("ManualTask_SwitchTitle".Resolve(), string.Format("ManualTask_SwitchMessage".Resolve(), current.TaskId, task.Id),
                "ManualTask_SwitchButton".Resolve(), "ManualTask_KeepButton".Resolve()))
        {
            return false;
        }

        if (Active is not { } same || !SameTask(same, specFolder, task.Id))
        {
            _reviewedFiles = null;
            Active = new ManualTask(specFolder, task.Id, task.Title, task.Covers, _time.GetUtcNow(), _snapshot.Create(Root));
            await SaveAsync(Active);
        }

        _workMode.Set(WorkMode.Code);
        var files = TaskFileResolver.Resolve(Root, task.Id, task.Title, TraceFile.Read(specFolder));
        foreach (var file in files)
        {
            _documents?.OpenFile(file);
        }

        if (files.Count == 0)
        {
            _navigation?.NavigateTo(typeof(ExplorerViewModel).FullName!);
        }

        return true;
    }

    public IReadOnlyList<ChangedFile> GetChangedFiles() =>
        Active is { } task && !string.IsNullOrWhiteSpace(Root) ? _snapshot.ChangedSince(Root, task.SnapshotRef) : [];

    // R9.3: leaves the hand edit going; the Spec segment shows its badge.
    public void BackToSpec()
    {
        _workMode.Set(WorkMode.Spec);
        _navigator?.ShowPhase(null);
    }

    // R9.3: ends the hand edit and leaves the task open. Nothing is traced.
    public async Task StopAsync()
    {
        if (Active is null)
        {
            return;
        }

        _reviewedFiles = null;
        Active = null;
        await SaveAsync(null);
    }

    // R9.6, R9.7. Returns true when the task was ticked.
    public async Task<bool> MarkDoneAsync()
    {
        if (Active is not { } task)
        {
            return false;
        }

        var changed = GetChangedFiles();
        if (changed.Count == 0 && !await _dialogs.ConfirmAsync("ManualTask_MarkDoneTitle".Resolve(),
                string.Format("ManualTask_NothingChanged".Resolve(), task.TaskId), "ManualTask_MarkDoneButton".Resolve(), "ManualTask_KeepButton".Resolve()))
        {
            return false;
        }

        if (!await ReviewedAsync(task, changed))
        {
            return false;
        }

        // R9.7: the task is ticked in the spec it came from, so that spec must be the open one.
        var open = _spec.GetBuildContext()?.Spec.FolderPath;
        var ticked = open is not null && PathEquals(open, task.SpecFolder) ? await _spec.MarkTasksDoneAsync([task.TaskId]) : 0;
        if (ticked == 0)
        {
            await _dialogs.InfoAsync("ManualTask_MarkDoneTitle".Resolve(),
                string.Format((open is null || !PathEquals(open, task.SpecFolder) ? "ManualTask_OtherSpec" : "ManualTask_NotOpen").Resolve(), task.TaskId, Path.GetFileName(task.SpecFolder)),
                "ManualTask_Close".Resolve());
            return false;
        }

        _trace.RecordManual(task.SpecFolder, task.TaskId, changed);
        ClearReview();
        Active = null;
        await SaveAsync(null);
        _workMode.Set(WorkMode.Spec);
        _navigator?.ShowPhase(SpecPhase.Tasks);
        return true;
    }

    // R9.6.1: with review Required or Super strict, the changed files go into the Code session's Review
    // (before = the snapshot, after = disk) and Mark done waits until every file is ticked there.
    private async Task<bool> ReviewedAsync(ManualTask task, IReadOnlyList<ChangedFile> changed)
    {
        // The Code session's review follows the same policy (Epic 37) as everything else.
        if (!_sessions.Code.CodeReview.IsEnforced || changed.Count == 0)
        {
            return true;
        }

        var paths = changed.Select(c => c.Path).ToList();
        if (_reviewedFiles is { } reviewed && reviewed.SequenceEqual(paths, StringComparer.Ordinal))
        {
            if (_sessions.Code.CodeReview.CanApplyAll())
            {
                return true;
            }

            await _dialogs.InfoAsync("ManualTask_MarkDoneTitle".Resolve(), "ManualTask_ReviewFirst".Resolve(), "ManualTask_Close".Resolve());
            return false;
        }

        var files = changed.Select(c => new ProposedFileChangeViewModel(c.Path, ReadDisk(c.Path), _snapshot.ReadBefore(Root, task.SnapshotRef, c.Path) ?? string.Empty)).ToList();
        _sessions.Code.Results.SetResult(string.Format("ManualTask_ReviewTutorial".Resolve(), task.TaskId, task.TaskText), files, Root);
        _reviewedFiles = paths;
        OnPropertyChanged(nameof(IsAwaitingReview));
        _workMode.Set(WorkMode.Code);
        await _dialogs.InfoAsync("ManualTask_MarkDoneTitle".Resolve(), "ManualTask_ReviewFirst".Resolve(), "ManualTask_Close".Resolve());
        return false;
    }

    private void ClearReview()
    {
        if (_reviewedFiles is null)
        {
            return;
        }

        // The review was only for ticking; its "proposals" are already on disk.
        _sessions.Code.Results.SetResult(string.Empty, [], Root);
        _reviewedFiles = null;
        OnPropertyChanged(nameof(IsAwaitingReview));
    }

    private string ReadDisk(string relativePath)
    {
        try
        {
            var path = Path.Combine(Root, relativePath);
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static bool SameTask(ManualTask task, string specFolder, string taskId) =>
        PathEquals(task.SpecFolder, specFolder) && string.Equals(task.TaskId, taskId, StringComparison.OrdinalIgnoreCase);

    private static bool PathEquals(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal);

    private async Task<Dictionary<string, ManualTask>> ReadAllAsync()
    {
        try
        {
            return await _settings.ReadSettingAsync<Dictionary<string, ManualTask>>(WorkModeSettingsKeys.ManualTaskByFolder) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogWarning(ex, "Couldn't read the saved hand edits.");
            return [];
        }
    }

    private async Task SaveAsync(ManualTask? task)
    {
        if (string.IsNullOrWhiteSpace(Root))
        {
            return;
        }

        try
        {
            var all = await ReadAllAsync();
            var key = WorkModeService.FolderKey(Root);
            if (task is null)
            {
                all.Remove(key);
            }
            else
            {
                all[key] = task;
            }

            await _settings.SaveSettingAsync(WorkModeSettingsKeys.ManualTaskByFolder, all);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't save the hand edit for {Folder}.", Root);
        }
    }
}

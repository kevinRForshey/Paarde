using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/code-mode T21 (R9.1, R9.3, R9.5), design §7 "UI hooks". The task bar above the editor while a
// task is edited by hand, and the Edit code by hand command every task list binds to (with the
// task ID as its parameter). It also keeps the Code prompt's task chip in step with the task.
public sealed partial class ManualTaskBarViewModel : ObservableObject
{
    private readonly ManualTaskService _service;
    private readonly IWorkModeService _workMode;
    private readonly AgentSessions _sessions;

    [ObservableProperty]
    private int changedCount;

    public ManualTaskBarViewModel(ManualTaskService service, IWorkModeService workMode, AgentSessions sessions, OpenFilesViewModel? openFiles = null)
    {
        _service = service;
        _workMode = workMode;
        _sessions = sessions;
        service.PropertyChanged += OnServiceChanged;
        workMode.ModeChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsVisible));
            RefreshCount();
            EditByHandCommand.NotifyCanExecuteChanged();
        };
        sessions.Spec.Prompt.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PromptViewModel.IsRunning))
            {
                EditByHandCommand.NotifyCanExecuteChanged();
            }
        };

        if (openFiles is not null)
        {
            openFiles.FileSaved += _ => RefreshCount();
        }

        Sync();
    }

    public ManualTask? Active => _service.Active;

    public bool HasTask => _service.IsActive;

    // R9.3: above the editor in Code mode only; the Spec segment's badge covers Spec mode.
    public bool IsVisible => HasTask && _workMode.IsCode;

    public string Title => Active is { } task ? string.Format("ManualTask_Working".Resolve(), task.TaskId, task.TaskText) : string.Empty;

    public string ChangedCountText => ChangedCountFor(ChangedCount);

    public static string ChangedCountFor(int count) => count switch
    {
        0 => "ManualTask_ChangedNone".Resolve(),
        1 => "ManualTask_ChangedOne".Resolve(),
        _ => string.Format("ManualTask_ChangedCount".Resolve(), count),
    };

    // specs/code-mode T23 (NFR-5): the bar's and the task rows' labels, for the views' x:Static.
    public static string MarkDoneLabel => "ManualTask_MarkDoneButton".Resolve();

    public static string BackToSpecLabel => "ManualTask_BackToSpec".Resolve();

    public static string StopLabel => "ManualTask_Stop".Resolve();

    public static string StopTooltip => "ManualTask_StopTooltip".Resolve();

    public static string EditByHandLabel => "ManualTask_EditByHand".Resolve();

    public static string EditByHandTooltip => "ManualTask_EditByHandTooltip".Resolve();

    partial void OnChangedCountChanged(int value) => OnPropertyChanged(nameof(ChangedCountText));

    public void RefreshCount() => ChangedCount = IsVisible ? _service.GetChangedFiles().Count : 0;

    [RelayCommand(CanExecute = nameof(CanEditByHand))]
    private Task EditByHandAsync(string? taskId) => _service.EditByHandAsync(taskId);

    public bool CanEditByHand(string? taskId) => _service.FindEditable(taskId) is not null;

    [RelayCommand]
    private async Task MarkDoneAsync()
    {
        await _service.MarkDoneAsync();
        RefreshCount();
    }

    [RelayCommand]
    private void BackToSpec() => _service.BackToSpec();

    [RelayCommand]
    private Task StopAsync() => _service.StopAsync();

    private void OnServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ManualTaskService.Active) or null)
        {
            Sync();
        }
    }

    private void Sync()
    {
        OnPropertyChanged(nameof(Active));
        OnPropertyChanged(nameof(HasTask));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(Title));
        // R9.5: the chip shows while the task bar does, and goes when the hand edit ends.
        _sessions.Code.Prompt.Context?.SetTask(Active is { } task ? CodePromptBuilder.TaskChip(task) : null);
        RefreshCount();
        EditByHandCommand.NotifyCanExecuteChanged();
    }
}

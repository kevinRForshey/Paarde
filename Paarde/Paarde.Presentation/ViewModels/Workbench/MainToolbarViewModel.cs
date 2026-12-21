using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// How much of the toolbar fits (R1.6). The view picks one from its width.
public enum ToolbarDensity
{
    Full,
    Compact,
    Minimal,
}

// specs/tool-window-shell R1: the coloured main toolbar. Project badge and menu, branch,
// Back/Forward, the wizard stepper (the existing FlowRailViewModel, reused as-is so the stepper
// and the rail can't disagree), search, settings and the run group.
public sealed partial class MainToolbarViewModel : ObservableObject
{
    public const int BadgeColorCount = 8;

    // Widths below which the toolbar drops to Compact / Minimal (R1.6).
    public const double CompactBelow = 1280;
    public const double MinimalBelow = 1024;

    private readonly IFlowCoordinator _coordinator;
    private readonly IRecentProjects _recentProjects;
    private readonly IWorkbenchDocuments? _documents;
    private readonly INavigationService _navigation;
    private readonly IWorkModeService? _workMode;
    private readonly PromptViewModel? _specPrompt;

    private readonly ManualTaskService? _manualTask;

    // specs/code-mode T21 (R9.3): the Spec segment's badge while a task is edited by hand.
    public bool HasManualTask => _manualTask?.IsActive == true;

    public string ManualTaskBadgeText => "ManualTask_Badge".Resolve();

    public MainToolbarViewModel(
        IFlowCoordinator coordinator,
        IRecentProjects recentProjects,
        StatusBarViewModel statusBar,
        FlowRailViewModel flowRail,
        RunPanelViewModel runPanel,
        CommandPaletteViewModel commandPalette,
        NavigationHistoryViewModel history,
        INavigationService navigation,
        TokenSaverViewModel tokenSaver,
        IWorkbenchDocuments? documents = null,
        IWorkModeService? workMode = null,
        AgentSessions? sessions = null,
        ManualTaskService? manualTask = null)
    {
        _coordinator = coordinator;
        _manualTask = manualTask;
        if (manualTask is not null)
        {
            manualTask.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(ManualTaskService.IsActive) or null)
                {
                    OnPropertyChanged(nameof(HasManualTask));
                }
            };
        }

        _recentProjects = recentProjects;
        _documents = documents;
        _navigation = navigation;
        StatusBar = statusBar;
        FlowRail = flowRail;
        flowRail.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FlowRailViewModel.IsVisible) or nameof(FlowRailViewModel.ShowLoop))
            {
                OnPropertyChanged(nameof(ShowStepper));
                OnPropertyChanged(nameof(ShowLoopBadge));
            }
        };
        RunPanel = runPanel;
        History = history;
        SearchCommand = commandPalette.OpenCommand;
        TokenSaver = tokenSaver;
        tokenSaver.Start();

        coordinator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath))
            {
                OnProjectChanged();
            }
        };
        statusBar.PropertyChanged += OnStatusBarPropertyChanged;
        recentProjects.Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRecentProjects));

        // specs/code-mode T6: the Spec | Code switch.
        _workMode = workMode;
        if (workMode is not null)
        {
            workMode.ModeChanged += (_, _) => OnModeChanged();
        }

        _specPrompt = sessions?.Spec.Prompt;
        if (_specPrompt is not null)
        {
            _specPrompt.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PromptViewModel.IsRunning))
                {
                    OnPropertyChanged(nameof(SpecBusy));
                }
            };
        }

        if (documents is WorkbenchDocumentsViewModel workbench)
        {
            workbench.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(WorkbenchDocumentsViewModel.Selected))
                {
                    RefreshFileBreadcrumb();
                }
            };
        }

        RefreshFileBreadcrumb();
    }

    // specs/code-mode T6 (R1.2, R1.3): the active work mode. Without a mode service (tests that
    // predate Code mode) the toolbar is always in Spec mode.
    public WorkMode Mode => _workMode?.Current ?? WorkMode.Spec;

    // Settable so the switch's two radio segments can bind both ways: checking one switches to it
    // (unchecking does nothing; the other segment's check does the work).
    public bool IsSpecMode
    {
        get => Mode == WorkMode.Spec;
        set
        {
            if (value)
            {
                SetModeCommand.Execute(WorkMode.Spec);
            }
        }
    }

    public bool IsCodeMode
    {
        get => Mode == WorkMode.Code;
        set
        {
            if (value)
            {
                SetModeCommand.Execute(WorkMode.Code);
            }
        }
    }

    // R1.2: at Minimal density the segments show icons, with the labels in their tooltips.
    public bool ShowModeLabels => Density != ToolbarDensity.Minimal;

    // R1.5: one sentence for each mode.
    public static string ModeSwitchTooltip =>
        "WorkMode_SpecTooltip".Resolve() + Environment.NewLine + "WorkMode_CodeTooltip".Resolve();

    public static string SpecModeTooltip => "WorkMode_SpecTooltip".Resolve();

    public static string CodeModeTooltip => "WorkMode_CodeTooltip".Resolve();

    // R6.2: the busy dot on the Spec segment.
    public static string SpecBusyTooltip => "WorkMode_SpecBusy".Resolve();

    // R4.1: the stepper in Spec mode, the active file's breadcrumb in its place in Code mode.
    public bool ShowStepper => IsSpecMode && FlowRail.IsVisible;

    public bool ShowLoopBadge => IsSpecMode && FlowRail.ShowLoop;

    public bool ShowFileBreadcrumb => IsCodeMode;

    // The selected file's path from the project folder, or the project's name with no file open.
    public ObservableCollection<string> FileBreadcrumb { get; } = [];

    // R6.2: a dot on the Spec segment while a Spec-mode agent run goes on in Code mode.
    public bool SpecBusy => IsCodeMode && _specPrompt?.IsRunning == true;

    // R1.3: clicking the active segment does nothing (the service ignores an equal set).
    [RelayCommand]
    private void SetMode(WorkMode mode) => _workMode?.Set(mode);

    [RelayCommand]
    private void ToggleMode() => _workMode?.Toggle();

    private void OnModeChanged()
    {
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(IsSpecMode));
        OnPropertyChanged(nameof(IsCodeMode));
        OnPropertyChanged(nameof(ShowStepper));
        OnPropertyChanged(nameof(ShowLoopBadge));
        OnPropertyChanged(nameof(ShowFileBreadcrumb));
        OnPropertyChanged(nameof(SpecBusy));
    }

    private void RefreshFileBreadcrumb()
    {
        IReadOnlyList<string> segments = (_documents as WorkbenchDocumentsViewModel)?.Selected is FileDocument file
            ? file.PathSegments
            : HasProject ? [ProjectName] : [];
        if (segments.SequenceEqual(FileBreadcrumb))
        {
            return;
        }

        FileBreadcrumb.Clear();
        foreach (var segment in segments)
        {
            FileBreadcrumb.Add(segment);
        }
    }

    public StatusBarViewModel StatusBar { get; }

    public FlowRailViewModel FlowRail { get; }

    public RunPanelViewModel RunPanel { get; }

    public NavigationHistoryViewModel History { get; }

    public IRelayCommand SearchCommand { get; }

    // specs/token-optimization R1: the "Save tokens" checkbox and its menu.
    public TokenSaverViewModel TokenSaver { get; }

    public ObservableCollection<string> RecentProjects => _recentProjects.Items;

    public bool HasRecentProjects => RecentProjects.Count > 0;

    public string ProjectPath => _coordinator.WorkingDirectoryPath;

    public bool HasProject => !string.IsNullOrWhiteSpace(ProjectPath);

    public string ProjectName => HasProject ? FolderName(ProjectPath) : "No project";

    public string BadgeInitials => HasProject ? Initials(FolderName(ProjectPath)) : "?";

    // R1.3.1: the same project always gets the same colour, on every run and machine.
    public int BadgeColorIndex => HasProject ? (int)(Fnv1a32(NormalizePath(ProjectPath)) % BadgeColorCount) : 0;

    public string? BranchName => StatusBar.GitBranchName;

    public bool HasBranch => !string.IsNullOrEmpty(BranchName);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowProjectName), nameof(ShowBranch), nameof(ShowRunConfiguration), nameof(ShowStepTitles), nameof(ShowModeLabels))]
    private ToolbarDensity density = ToolbarDensity.Full;

    // R1.6 narrowing order: the run configuration's name goes first, then the branch, then the
    // project name (the badge stays).
    public bool ShowRunConfiguration => Density == ToolbarDensity.Full;

    public bool ShowBranch => HasBranch && Density != ToolbarDensity.Minimal;

    public bool ShowProjectName => Density != ToolbarDensity.Minimal;

    // R1.6: below full width the stepper keeps its numbered markers only; each marker's tooltip
    // keeps the step's name.
    public bool ShowStepTitles => Density == ToolbarDensity.Full;

    public void UpdateWidth(double width) =>
        Density = width < MinimalBelow ? ToolbarDensity.Minimal
            : width < CompactBelow ? ToolbarDensity.Compact
            : ToolbarDensity.Full;

    // The project menu refreshes its list when it opens.
    [RelayCommand]
    private void RefreshRecentProjects() => _recentProjects.Refresh();

    [RelayCommand]
    private Task OpenFolderAsync() => _recentProjects.PickAndOpenAsync();

    [RelayCommand]
    private Task OpenRecentProjectAsync(string? path) =>
        string.IsNullOrWhiteSpace(path) ? Task.CompletedTask : _recentProjects.OpenAsync(path);

    [RelayCommand]
    private void OpenSettings()
    {
        if (_documents is not null)
        {
            _documents.OpenToolPage(typeof(SettingsViewModel));
        }
        else
        {
            _navigation.NavigateTo(typeof(SettingsViewModel).FullName!);
        }
    }

    private void OnProjectChanged()
    {
        OnPropertyChanged(nameof(ProjectPath));
        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(ProjectName));
        OnPropertyChanged(nameof(BadgeInitials));
        OnPropertyChanged(nameof(BadgeColorIndex));
        RefreshFileBreadcrumb();
    }

    private void OnStatusBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StatusBarViewModel.GitBranchName))
        {
            OnPropertyChanged(nameof(BranchName));
            OnPropertyChanged(nameof(HasBranch));
            OnPropertyChanged(nameof(ShowBranch));
        }
    }

    // Splits on both separators: a Windows path can reach here on any OS (recent projects, settings).
    public static string FolderName(string path) =>
        path.TrimEnd('/', '\\').Split('/', '\\')[^1] is { Length: > 0 } name ? name : path;

    // "todo-cli" → "TC", "my_app" → "MA", "myProject" → "MP", "Paarde" → "PA", "x" → "X".
    public static string Initials(string name)
    {
        var words = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var c in name)
        {
            if (c is '-' or '_' or '.' or ' ')
            {
                Flush();
                continue;
            }

            if (char.IsUpper(c) && current.Length > 0 && char.IsLower(current[^1]))
            {
                Flush();
            }

            if (char.IsLetterOrDigit(c))
            {
                current.Append(c);
            }
        }

        Flush();

        var initials = words.Count switch
        {
            0 => "?",
            1 => words[0].Length > 1 ? words[0][..2] : words[0],
            _ => string.Concat(words[0][0], words[1][0]),
        };
        return initials.ToUpperInvariant();

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }
    }

    // Separators and trailing slashes don't change the colour; neither does case (Windows paths).
    public static string NormalizePath(string path) => path.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

    // FNV-1a, not string.GetHashCode: that one is randomised per process (R1.3.1).
    public static uint Fnv1a32(string text)
    {
        var hash = 2166136261u;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= 16777619u;
        }

        return hash;
    }
}

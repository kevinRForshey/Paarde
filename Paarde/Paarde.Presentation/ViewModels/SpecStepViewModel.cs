using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Helpers;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Flow;

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.ViewModels;

// The guided flow's Spec step (specs/sdd-workflow R2, R3). With no specs yet it asks for a few
// sentences and has the agent draft a task list; otherwise it's a picker over the project's specs,
// the open spec's phase bar (Requirements → Design → Tasks) and the selected phase's document. Its
// big button is always the next gate action: write, approve, move on, and finally build.
public sealed partial class SpecStepViewModel : ObservableObject, IFlowStepPage, INavigationAware, IDisposable
{
    private readonly IFlowCoordinator _coordinator;
    private readonly SpecTodoViewModel _spec;
    private readonly PromptViewModel _prompt;
    private readonly IPromptResultStore _results;
    private readonly BuildStepViewModel _build;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<ISpecFolderWatcher> _watcherFactory;
    private readonly ILocalSettingsService _settings;
    private readonly SpecDraftRunner _drafter;
    private readonly SpecApprovalChecks? _approvalChecks;
    private readonly IChangeImpactDialog? _impactDialog;
    private bool _syncingSelection;
    private bool _justDrafted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker))]
    private bool hasSpecs;

    [ObservableProperty]
    private SpecPickerOption? selectedSpec;

    // "Describe the feature" panel: shown when there are no specs, or after New spec.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker), nameof(ShowChecklist), nameof(ShowWorkspace))]
    private bool showDescribe;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DraftSpecCommand), nameof(WriteSpecMyselfCommand), nameof(DraftRequirementsCommand))]
    private string featureDescription = string.Empty;

    // R3.7: the new spec's name (its folder under specs/); taken from the description when empty.
    [ObservableProperty]
    private string specName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker), nameof(ShowChecklist), nameof(ShowWorkspace))]
    [NotifyCanExecuteChangedFor(nameof(DraftSpecCommand), nameof(WriteSpecMyselfCommand), nameof(DraftRequirementsCommand))]
    private bool isDrafting;

    [ObservableProperty]
    private string draftError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWorkspace), nameof(ShowChecklist), nameof(Checklist), nameof(ProgressText), nameof(HasSpecOpen))]
    private SpecWorkspaceViewModel? workspace;

    [ObservableProperty]
    private string flowPrimaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? flowPrimaryCommand;

    [ObservableProperty]
    private bool flowPrimaryIsNavigationOnly;

    // specs/ease-of-use R8.1: Ctrl+Enter may run it (navigate, draft, run the agent, run checks).
    [ObservableProperty]
    private bool flowPrimaryIsKeyboardSafe;

    [ObservableProperty]
    private string? flowStatus;

    [ObservableProperty]
    private string? flowInstruction;

    [ObservableProperty]
    private string? flowHelp;

    [ObservableProperty]
    private bool flowPrimaryPulse;

    private readonly ILogger<SpecStepViewModel> _logger;

    public SpecStepViewModel(
        IFlowCoordinator coordinator,
        SpecTodoViewModel spec,
        PromptViewModel prompt,
        IPromptResultStore results,
        BuildStepViewModel build,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        Func<ISpecFolderWatcher> watcherFactory,
        ILocalSettingsService settings,
        SpecApprovalChecks? approvalChecks = null,
        ILogger<SpecStepViewModel>? logger = null,
        QuickRunViewModel? quickRun = null,
        ISpecStepNavigator? navigator = null,
        IAgentGate? agentGate = null,
        AgentCostLedger? ledger = null,
        Microsoft.Extensions.Options.IOptions<LocalSettingsOptions>? options = null,
        IChangeImpactDialog? impactDialog = null,
        TraceViewModel? trace = null,
        ManualTaskBarViewModel? manualTask = null)
    {
        ManualTask = manualTask;
        _impactDialog = impactDialog;
        Trace = trace;
        _opensLastSpec = options is null || options.Value.ReopenLastProject;
        QuickRun = quickRun;
        WatchCost(ledger);
        WatchAgentGate(agentGate);
        if (navigator is not null)
        {
            navigator.PhaseRequested += (_, phase) => ShowPhase(phase);
            navigator.NewSpecRequested += (_, request) => OnNewSpecRequested(request);
        }

        if (quickRun is not null)
        {
            quickRun.PropertyChanged += (_, e) => OnQuickRunChanged(quickRun, e.PropertyName);
            quickRun.Finished += (_, _) => OnNavigatedTo(this);
            quickRun.HandedOff += (_, handoff) => OnQuickRunHandedOff(handoff);
        }

        _approvalChecks = approvalChecks;
        if (approvalChecks is not null)
        {
            approvalChecks.PolicyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(ReviewBadgeText));
                OnPropertyChanged(nameof(ReviewPolicyProblem));
            };
        }

        _logger = logger ?? NullLogger<SpecStepViewModel>.Instance;
        _coordinator = coordinator;
        _spec = spec;
        _prompt = prompt;
        _results = results;
        _build = build;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _watcherFactory = watcherFactory;
        _settings = settings;
        _drafter = new SpecDraftRunner(prompt, results, _logger);
        _spec.PropertyChanged += OnSpecPropertyChanged;
        _coordinator.StateChanged += (_, _) => OnCoordinatorStateChanged();
        UpdatePrimary();
    }

    public FlowStep FlowStep => FlowStep.Spec;

    // specs/enforced-code-review R1.5, R8.4: "Review enforced · Required" or "Review enforced by project · …".
    public string? ReviewBadgeText => _approvalChecks?.BadgeText;

    // R8.6: the project's review policy couldn't be read, so Required is enforced.
    public string? ReviewPolicyProblem => _approvalChecks?.PolicyProblem;

    // specs/spec-closed-loop R2.7: the Trace tab, attached to each spec opened here.
    public TraceViewModel? Trace { get; }

    // The agent's live output while it drafts a spec.
    public PromptViewModel Prompt => _prompt;

    public ObservableCollection<SpecPickerOption> Specs { get; } = new();

    public bool ShowPicker => HasSpecs && !ShowDescribe && !IsDrafting && !ShowQuickRun;

    public bool HasSpecOpen => Workspace is not null;

    // The phase bar and the selected phase's document.
    public bool ShowWorkspace => Workspace is not null && !ShowDescribe && !IsDrafting && !ShowQuickRun;

    // The open spec's task checklist (the Tasks phase), for hosts that show it on its own.
    public IReadOnlyList<SpecChecklistRow> Checklist => Workspace?[SpecPhase.Tasks].Checklist ?? (IReadOnlyList<SpecChecklistRow>)[];

    public bool ShowChecklist => ShowWorkspace && Checklist.Count > 0;

    public string ProgressText => Workspace?[SpecPhase.Tasks].ProgressText ?? string.Empty;

    public bool IsReworking => _coordinator.LastEntryReason == FlowEntryReason.Rework && _coordinator.CurrentStep == FlowStep.Spec;

    public void Dispose() => Workspace?.Dispose();

    public async Task RefreshAsync()
    {
        await _spec.RefreshAsync();
        RefreshSpecList();
        if (!HasSpecs)
        {
            CloseWorkspace();
            ShowDescribe = !ShowQuickRun;
            UpdatePrimary();
            return;
        }

        var current = Workspace is { } open ? Specs.FirstOrDefault(o => o.Key == SpecKey(open.Spec)) : null;
        if (current is not null)
        {
            Workspace!.HighlightOpenTasks = IsReworking;
            Workspace.Reload();
            SyncSelection();
        }
        else
        {
            await OpenSpecOnArrivalAsync();
        }

        UpdatePrimary();
    }

    private void RefreshSpecList()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var found = string.IsNullOrWhiteSpace(folder) ? [] : SpecFolderDiscovery.Group(folder, SpecFileDiscovery.Discover(folder));
        if (Workspace?.Spec is { } open && !found.Any(s => SpecKey(s) == SpecKey(open)) &&
            (open.FolderPath is { } f ? Directory.Exists(f) : File.Exists(open.TasksPath)))
        {
            found = [.. found, open];
        }

        _syncingSelection = true;
        try
        {
            Specs.Clear();
            foreach (var spec in found)
            {
                Specs.Add(new SpecPickerOption(spec, SpecGate.Evaluate(spec, ReadStatus(spec))));
            }
        }
        finally
        {
            _syncingSelection = false;
        }

        HasSpecs = Specs.Count > 0;
    }

    private static SpecStatus ReadStatus(SpecFolder spec) => spec.FolderPath is { } f ? SpecStatusFile.Read(f) : new SpecStatus();

    internal static string SpecKey(SpecFolder spec) => Path.GetFullPath(spec.FolderPath ?? spec.TasksPath);

    private static bool PathEquals(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void SyncSelection()
    {
        _syncingSelection = true;
        try
        {
            SelectedSpec = Workspace is { } open ? Specs.FirstOrDefault(s => s.Key == SpecKey(open.Spec)) : null;
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    partial void OnSelectedSpecChanged(SpecPickerOption? value)
    {
        OnPropertyChanged(nameof(SpecCostText));
        if (_syncingSelection || value is null)
        {
            return;
        }

        _ = OpenAsync(value.Spec, remember: true);
    }

    // R3.2: opening a spec selects its first phase that isn't approved. The task list is also
    // opened in the ToDo editor model, which the Build step and Edit tasks work from.
    internal async Task OpenAsync(SpecFolder spec, bool remember)
    {
        _justDrafted = false;
        CloseWorkspace();
        var project = _coordinator.WorkingDirectoryPath;
        var workspace = new SpecWorkspaceViewModel(spec, _dialogs, _dispatcher, _watcherFactory())
        {
            HighlightOpenTasks = IsReworking,
            Drafter = _drafter,
            ApprovalChecks = _approvalChecks,
            ProjectFolder = string.IsNullOrWhiteSpace(project) ? null : project,
            OpenTaskEditor = EditSpecCommand,
            ImpactDialog = _impactDialog,
            // specs/spec-closed-loop R3.4: reopening goes through the open task list, so the
            // checklist editor and the Build step see it at once.
            ReopenTasks = async notes =>
            {
                await SyncTasksDocumentAsync();
                return await _spec.ReopenTasksAsync(notes);
            },
        };
        workspace.Changed += OnWorkspaceChanged;
        Workspace = workspace;
        Trace?.Attach(workspace, workspace.ProjectFolder);
        SyncSelection();
        await SyncTasksDocumentAsync();
        if (remember)
        {
            await RememberSpecAsync(spec);
        }

        UpdatePrimary();
    }

    private void CloseWorkspace()
    {
        if (Workspace is { } old)
        {
            old.Changed -= OnWorkspaceChanged;
            Trace?.Attach(null, null);
            old.Dispose();
            Workspace = null;
        }
    }

    private async Task SyncTasksDocumentAsync()
    {
        if (Workspace?.Spec.TasksPath is { } tasks && File.Exists(tasks) &&
            (_spec.OpenSpecPath is not { } open || !PathEquals(open, tasks)))
        {
            await _spec.OpenSpecFileAsync(tasks);
        }
    }

    private void OnWorkspaceChanged(object? sender, EventArgs e)
    {
        if (SelectedSpec is { } option && Workspace is { } ws && option.Key == SpecKey(ws.Spec))
        {
            option.Update(ws.Gate);
        }

        OnPropertyChanged(nameof(Checklist));
        OnPropertyChanged(nameof(ShowChecklist));
        OnPropertyChanged(nameof(ProgressText));
        _ = SyncTasksDocumentAsync();
        UpdatePrimary();
    }

    private void OnCoordinatorStateChanged()
    {
        if (Workspace is { } ws && ws.HighlightOpenTasks != IsReworking)
        {
            ws.HighlightOpenTasks = IsReworking;
        }

        UpdatePrimary();
    }

    // The ToDo editor saved or reloaded the task list: re-evaluate the gate.
    private void OnSpecPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecTodoViewModel.DocumentText) && Workspace is { } ws &&
            _spec.OpenSpecPath is { } open && PathEquals(open, ws.Spec.TasksPath))
        {
            ws.Reload();
        }
    }

    [RelayCommand]
    private void NewSpec()
    {
        DraftError = string.Empty;
        ShowDescribe = true;
        UpdatePrimary();
    }

    [RelayCommand]
    private void CancelNewSpec()
    {
        DraftError = string.Empty;
        ShowDescribe = !HasSpecs;
        UpdatePrimary();
    }

    // The full ToDo editor for the task list, still inside the Spec step; its "Done editing"
    // comes back here.
    [RelayCommand]
    private void EditSpec() =>
        _coordinator.GoToPage(typeof(SpecTodoViewModel).FullName!, FlowStep.Spec, FlowEntryReason.User);

    // The phase after the selected one (Requirements → Design → Tasks).
    [RelayCommand]
    private void NextPhase()
    {
        if (Workspace is { } ws && ws.VisiblePhases.FirstOrDefault(p => p.Phase > ws.SelectedPhase.Phase) is { } next)
        {
            ws.SelectedPhase = next;
        }
    }

    // R3.6: after approving a phase, the next one is drafted straight away.
    [RelayCommand]
    private async Task DraftNextPhaseAsync()
    {
        if (Workspace is { } ws && ws.VisiblePhases.FirstOrDefault(p => p.Phase > ws.SelectedPhase.Phase) is { } next)
        {
            ws.SelectedPhase = next;
            await next.DraftCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private async Task BuildAsync()
    {
        await SyncTasksDocumentAsync();
        _build.PrepareFromSpec();
        _coordinator.GoTo(FlowStep.Implement, FlowEntryReason.Next);
    }

    [RelayCommand]
    private void GoToTest() => _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);

    [RelayCommand]
    private void CancelDraft() => _drafter.Cancel();

    private bool CanDraft() => !IsDrafting && !_prompt.IsRunning && !string.IsNullOrWhiteSpace(FeatureDescription)
        && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath) && _agentGate?.IsBlocked != true;

    // Has the agent turn the description into specs/<name>/tasks.md (a quick spec), then opens it.
    [RelayCommand(CanExecute = nameof(CanDraft))]
    private async Task DraftSpecAsync()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var target = SpecScaffold.NewSpecPath(folder, NewSpecNameSource);
        var relative = Path.GetRelativePath(folder, target).Replace('\\', '/');

        DraftError = string.Empty;
        IsDrafting = true;
        UpdatePrimary();
        try
        {
            var result = await _drafter.RunAsync(DraftPrompt(FeatureDescription, relative), folder, target);
            if (!result.Succeeded)
            {
                DraftError = result.Cancelled ? string.Empty : result.Error ?? string.Empty;
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, result.Content);
            var description = FeatureDescription;
            ClearNewSpecForm();
            await OpenNewSpecAsync(Path.GetDirectoryName(target)!);
            if (Workspace is { } ws)
            {
                ws.Description = description;
            }

            _justDrafted = true;
        }
        // Boundary: drafting runs Claude Code and writes the result. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Drafting the spec failed.");
            DraftError = $"Couldn't draft the spec: {ex.Message}";
        }
        finally
        {
            IsDrafting = false;
            UpdatePrimary();
        }
    }

    private bool CanDraftRequirements() => CanDraft();

    // R3.7: the primary way to start: a full spec whose requirements the agent drafts from the
    // description. The spec opens straight away on its Requirements phase, which shows the
    // progress, and any failure with Try again / Write it myself (R4.5).
    [RelayCommand(CanExecute = nameof(CanDraftRequirements))]
    private async Task DraftRequirementsAsync()
    {
        var specFolder = Path.GetDirectoryName(SpecScaffold.NewSpecPath(_coordinator.WorkingDirectoryPath, NewSpecNameSource))!;
        var description = FeatureDescription;
        try
        {
            Directory.CreateDirectory(specFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DraftError = $"Couldn't create the spec folder: {ex.Message}";
            return;
        }

        ClearNewSpecForm();
        await OpenNewSpecAsync(specFolder);
        if (Workspace is not { } ws)
        {
            return;
        }

        ws.Description = description;
        ws.SelectedPhase = ws[SpecPhase.Requirements];
        _justDrafted = true;
        await ws.SelectedPhase.DraftCommand.ExecuteAsync(null);
        UpdatePrimary();
    }

    // The folder name comes from the name if one was given, otherwise from the description.
    private string NewSpecNameSource => string.IsNullOrWhiteSpace(SpecName) ? FeatureDescription : SpecName;

    private void ClearNewSpecForm()
    {
        FeatureDescription = string.Empty;
        SpecName = string.Empty;
        DraftError = string.Empty;
        ShowDescribe = false;
        _pickedHere = false;
    }

    // A new full spec: requirements.md from the template, with the description as its context,
    // opened for editing in place.
    [RelayCommand(CanExecute = nameof(CanWriteMyself))]
    private async Task WriteSpecMyselfAsync()
    {
        var specFolder = Path.GetDirectoryName(SpecScaffold.NewSpecPath(_coordinator.WorkingDirectoryPath, NewSpecNameSource))!;
        try
        {
            var spec = SpecFolder.ForFolder(specFolder);
            var description = FeatureDescription;
            Directory.CreateDirectory(specFolder);
            await File.WriteAllTextAsync(spec.RequirementsPath, SpecScaffold.RequirementsStarter(spec.Name, description));
            ClearNewSpecForm();
            await OpenNewSpecAsync(specFolder);
            if (Workspace is { } opened)
            {
                opened.Description = description;
            }

            if (Workspace is { } ws)
            {
                ws.SelectedPhase = ws[SpecPhase.Requirements];
                ws.SelectedPhase.EditCommand.Execute(null);
            }
        }
        // Boundary: creating a spec writes a folder and files. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Creating the spec failed.");
            DraftError = $"Couldn't create the spec: {ex.Message}";
        }
        finally
        {
            UpdatePrimary();
        }
    }

    private bool CanWriteMyself() => !IsDrafting && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);

    private async Task OpenNewSpecAsync(string specFolder)
    {
        RefreshSpecList();
        var spec = Specs.FirstOrDefault(o => o.Key == Path.GetFullPath(specFolder))?.Spec ?? SpecFolder.ForFolder(specFolder);
        await OpenAsync(spec, remember: true);
    }

    public static string DraftPrompt(string description, string relativePath) => SpecPrompts.QuickTasks(description, relativePath);

    private void UpdatePrimary()
    {
        FlowPrimaryPulse = false;
        _coordinator.SetSpecProgress(FlowGuidance.SpecRailText(Workspace));
        _coordinator.SetBuildWaitingReason(FlowGuidance.BuildWaitingReason(Workspace?.Gate));
        if (IsDrafting)
        {
            Set("Stop", CancelDraftCommand, false);
            FlowInstruction = "The agent is writing your task list.";
            FlowHelp = "This usually takes a minute or two. You'll see the tasks here when it's done.";
            return;
        }

        if (ShowQuickRun && QuickRun is { } quick)
        {
            Set(quick.FooterLabel, quick.FooterCommand, false);
            (FlowInstruction, FlowHelp) = (quick.FooterInstruction, quick.FooterHelp);
            return;
        }

        if (ShowDescribe)
        {
            UpdateDescribePrimary();
            return;
        }

        if (Workspace is not { } ws)
        {
            Set("Choose a spec", null, false);
            FlowInstruction = "Choose what to build.";
            FlowHelp = "Pick a spec from the list, or click New spec.";
            return;
        }

        var name = ws.Spec.Name;
        var phase = ws.SelectedPhase;
        var title = phase.Title.ToLowerInvariant();
        var state = ws.Gate[phase.Phase];

        if (ws.IsDrafting)
        {
            Set("Stop", CancelDraftCommand, false);
            FlowInstruction = ws.DraftingText;
            FlowHelp = "This usually takes a minute or two. Nothing changes until it's done.";
            return;
        }

        if (phase.HasProposal)
        {
            Set("Accept the changes ✓", phase.AcceptProposalCommand, false);
            FlowInstruction = $"Check the agent's changes to the {title} for {name}.";
            FlowHelp = $"Added lines are marked +, removed lines -. Discard keeps the {title} as it is.";
            return;
        }

        if (phase.IsEditing)
        {
            Set($"Save the {title}", phase.SaveEditCommand, false);
            FlowInstruction = $"Editing the {title} for {name}.";
            FlowHelp = "Save when you're done, or Cancel to leave it as it was.";
            return;
        }

        // specs/enforced-code-review R4.2, specs/clean-flow-ui R4.9: the quiz stands between the user
        // and Approve. Once it's passed, the usual Approve label below comes back.
        if (phase.ApprovalCheck is { IsPassed: false } check)
        {
            var questions = check.Quiz.Length switch
            {
                0 => "the quiz",
                1 => "1 question",
                var n => $"{n} questions",
            };
            Set($"Answer {questions} to approve", check.FocusCommand, false);
            FlowInstruction = $"Answer {questions} about the {title} to approve {(phase.IsTasks ? "them" : "it")}.";
            FlowHelp = check.Quiz.IsBlocked
                ? check.Quiz.Question.Problem
                : "Code review is on, so each spec document gets a short quiz before it's approved.";
            return;
        }

        // specs/ease-of-use R9.4: never a fake Approve on a locked phase. The button opens the
        // phase that has to be approved first.
        if (state.IsLocked)
        {
            var blocking = ws.VisiblePhases.FirstOrDefault(p => p.Phase < phase.Phase && !ws.Gate[p.Phase].IsApproved
                && ws.Gate[p.Phase].Status != PhaseStatus.Skipped);
            if (blocking is not null)
            {
                Set($"Open the {blocking.Title.ToLowerInvariant()} →", blocking.SelectCommand, true);
            }
            else
            {
                Set($"Approve the {title} ✓", null, false);
            }

            FlowInstruction = $"The {title} for {name} {(phase.IsTasks ? "have" : "has")} to wait.";
            FlowHelp = blocking?.Phase == SpecPhase.Requirements && phase.IsTasks
                ? "Approve the requirements first, then the design."
                : state.LockedReason;
            return;
        }

        // Changed tasks still build (the decision in requirements.md: warn, don't block).
        if (phase.IsTasks && (ws.Kind == SpecKind.SingleDocument || state.Status is PhaseStatus.Approved or PhaseStatus.Changed))
        {
            UpdateBuildPrimary(ws, name);
            return;
        }

        switch (state.Status)
        {
            case PhaseStatus.Missing when phase.CanDraft && _agentGate?.IsBlocked != true:
                Set(phase.HasDraftError ? "Try again" : $"Draft the {title} with agent →",
                    phase.HasDraftError ? phase.TryAgainCommand : phase.DraftCommand, false, keyboardSafe: true);
                FlowInstruction = $"Write the {title} for {name}.";
                FlowHelp = phase.DraftError ?? phase.Purpose;
                return;

            case PhaseStatus.Missing:
                Set($"Write the {title} →", phase.WriteFromTemplateCommand, false, keyboardSafe: true);
                FlowInstruction = $"Write the {title} for {name}.";
                FlowHelp = (phase.CanDraft ? _agentGate?.Reason : null) ?? phase.Purpose;
                return;

            case PhaseStatus.Draft:
            case PhaseStatus.Changed:
                Set($"Approve {title} ✓", phase.ApproveCommand, false);
                FlowPrimaryPulse = _justDrafted;
                FlowInstruction = _justDrafted && phase.IsTasks
                    ? $"Here's the plan for {name}. Does it look right?"
                    : $"Review the {title} for {name}.";
                FlowHelp = state.Status == PhaseStatus.Changed
                    ? "It changed since you approved it. Approve it again when it looks right."
                    : phase.IsTasks && phase.CoverageText is { } coverage
                        ? coverage
                        : phase.Purpose;
                return;
        }

        if (phase.NeedsReview)
        {
            Set($"Approve {title} again ✓", phase.ApproveCommand, false);
            FlowInstruction = $"Check the {title} for {name} still fits.";
            FlowHelp = phase.RequirementChangeText is { } changed
                ? char.ToUpperInvariant(changed[0]) + changed[1..] + "."
                : "An earlier phase changed after you approved this one.";
            return;
        }

        if (ws.VisiblePhases.FirstOrDefault(p => p.Phase > phase.Phase) is { } next)
        {
            if (next.IsMissing && next.CanDraft)
            {
                Set($"Draft the {next.Title.ToLowerInvariant()} with agent →", DraftNextPhaseCommand, false, keyboardSafe: true);
                FlowInstruction = $"{phase.Title} approved.";
                FlowHelp = $"Next, the agent drafts the {next.Title.ToLowerInvariant()} from the approved {title}.";
                return;
            }

            Set($"{next.Title} →", NextPhaseCommand, true);
            FlowInstruction = $"{phase.Title} approved.";
            FlowHelp = next.IsMissing ? $"Next, write the {next.Title.ToLowerInvariant()}." : $"Next, review the {next.Title.ToLowerInvariant()}.";
            return;
        }

        UpdateBuildPrimary(ws, name);
    }

    // R2.4: the Tasks phase once approved (or a single-document task list).
    private void UpdateBuildPrimary(SpecWorkspaceViewModel ws, string name)
    {
        var gate = ws.Gate;
        if (gate.CanBuild)
        {
            var open = gate.OpenTaskCount;
            // One task per run: each Build round builds the next open task only.
            Set("Build the next task →", BuildCommand, true);
            FlowPrimaryPulse = _justDrafted;
            if (IsReworking)
            {
                FlowInstruction = "Update the spec, then build again.";
                FlowHelp = "The highlighted tasks are still open. Click Edit tasks to change them.";
            }
            else
            {
                FlowInstruction = $"Ready to build {name}.";
                var tasks = ws[SpecPhase.Tasks];
                FlowHelp = tasks.NeedsReview && tasks.RequirementChangeText is { } changed
                    ? char.ToUpperInvariant(changed[0]) + changed[1..] + ". Check the marked tasks still fit, or build anyway."
                    : tasks.NeedsReview
                    ? "An earlier phase changed after you approved the tasks. Check they still fit, or build anyway."
                    : tasks.Status == PhaseStatus.Changed
                        ? "The tasks changed since you approved them. Approve them again, or build anyway."
                        : $"{open} task{(open == 1 ? " is" : "s are")} left to build, one at a time. You can test and save after each.";
            }

            return;
        }

        if (gate.TaskCount > 0 && gate.OpenTaskCount == 0)
        {
            Set("Test it →", GoToTestCommand, true);
            FlowInstruction = $"Every task in {name} is done.";
            FlowHelp = "Continue to test it, or pick another spec.";
            return;
        }

        Set("Build", null, false);
        FlowInstruction = $"{name} has nothing to build yet.";
        FlowHelp = gate.BuildBlockedReason;
    }

    private void Set(string label, ICommand? command, bool navigationOnly, bool keyboardSafe = false)
    {
        FlowPrimaryLabel = label;
        FlowPrimaryCommand = command;
        FlowPrimaryIsNavigationOnly = navigationOnly;
        FlowPrimaryIsKeyboardSafe = navigationOnly || keyboardSafe;
    }

    partial void OnFlowHelpChanged(string? value) => FlowStatus = value;
}

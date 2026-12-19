using System.Collections.ObjectModel;
using System.Diagnostics;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Models;

using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.Prompt;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Presentation.ViewModels;

public partial class PromptViewModel : ObservableRecipient
{
    private const string PromptSettingsKey = "SavedPrompt";
    private const string TimeoutSecondsSettingsKey = "PromptTimeoutSeconds";
    private const string PresetSettingsKey = "SavedPromptPreset";
    private const string DepthSettingsKey = "SavedTutorialDepth";
    private const string ContextPathsSettingsKey = "SavedContextPaths";
    private const int DefaultTimeoutSeconds = 300;

    // Keeps the quick-switch list to a glance-able size, same rationale/value as
    // MainViewModel.MaxRecentProjects (T8.2.1's dashboard list this mirrors).
    private const int MaxRecentWorkingDirectories = 5;

    private readonly ILlmRunner _llmRunner;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IFolderPickerService _folderPickerService;
    private readonly IFilePickerService _filePickerService;
    private readonly IPromptResultStore _promptResultStore;
    private readonly IRunSessionStore _runSessionStore;

    // What the next run is for, recorded with the session, and the spec task it builds, handed to the
    // result so applying it is traced (specs/spec-closed-loop R2.1). Set by LoadLaunchRequest; the
    // default is a plain Build run with no target.
    private (RunKind Kind, BuildTarget? Target) _launch;
    private readonly ICodebaseIndexService _codebaseIndexService;
    private readonly IWorkingDirectoryContext _workingDirectoryContext;
    private readonly ILogger<PromptViewModel> _logger;

    // specs/code-mode T4 (R5.8): which agent session this prompt belongs to. The Spec session's
    // prompt (built by DI with no options) keeps the original keys and owns the working directory.
    private readonly PromptSessionOptions _sessionOptions;
    private readonly string _promptSettingsKey;
    private readonly string _contextPathsSettingsKey;

    [ObservableProperty]
    private string promptText = string.Empty;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private NotificationSeverity statusSeverity = NotificationSeverity.Informational;

    // The agent's raw output (the JSON response, as streamed and then as finally returned) or a
    // failed run's error message.
    [ObservableProperty]
    private string cliOutput = string.Empty;

    // The readable part of the agent's output for the Compose page's "Agent output" panel: the
    // response's "tutorial" (or "answer") text, pulled out of the JSON live as it streams, then the
    // parsed tutorial (or the error message) once the run finishes. Never raw JSON.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAgentOutput))]
    private string agentOutputText = string.Empty;

    public bool ShowAgentOutput => IsRunning || !string.IsNullOrEmpty(AgentOutputText);

    // Live output buffering and the readable transcript (Prompt/PromptOutputStream).
    private readonly PromptOutputStream _output = new();

    // How often that output reaches the page (Prompt/LiveOutputPacer); _outputTimer pushes the rest.
    private readonly LiveOutputPacer _pacer = new();
    private IUiTimer? _outputTimer;

    // Builds the exact text a run sends (Prompt/PromptComposer).
    private readonly PromptComposer _composer;

    // Short status-line readout alongside the live output panel (character count so far).
    [ObservableProperty]
    private string streamProgressDisplay = string.Empty;

    [ObservableProperty]
    private bool isRunning;

    [ObservableProperty]
    private string workingDirectoryPath = string.Empty;

    // Fast project switching without leaving this page - MainViewModel's Recent Projects
    // only helps when landing on the Main page, not while already here. Selecting an
    // item just switches WorkingDirectoryPath and resets back to null (see
    // OnSelectedRecentWorkingDirectoryChanged) rather than staying "selected", since the real
    // current value is already shown in the working-directory text box above.
    public ObservableCollection<string> RecentWorkingDirectories { get; } = new();

    public bool HasRecentWorkingDirectories => RecentWorkingDirectories.Count > 0;

    [ObservableProperty]
    private string? selectedRecentWorkingDirectory;

    [ObservableProperty]
    private int timeoutSeconds = DefaultTimeoutSeconds;

    // Named presets/depth controls that append extra guidance onto the instruction
    // preamble (default or user-overridden, T5.3.2) ahead of the user's own prompt text.
    [ObservableProperty]
    private PromptPreset selectedPreset = PromptPreset.General;

    [ObservableProperty]
    private TutorialDepth selectedDepth = TutorialDepth.Standard;

    public IReadOnlyList<PromptPreset> AvailablePresets { get; } = Enum.GetValues<PromptPreset>();

    public IReadOnlyList<TutorialDepth> AvailableDepths { get; } = Enum.GetValues<TutorialDepth>();

    // files/folders the user attaches as extra context. A folder is read non-recursively -
    // only the files directly inside it - so attaching one can't silently sweep in .git/bin/obj/
    // node_modules; the user can attach a subfolder explicitly if they want more. Unreadable/binary
    // files are skipped when building the prompt (see PromptComposer.ContextFilesBlock) rather than failing
    // the whole run.
    public ObservableCollection<string> AttachedPaths { get; } = new();

    [ObservableProperty]
    private string? selectedAttachedPath;

    // The prompt TextBox's `@`-mention popup content, driven by MentionTriggerDetector
    // (code-behind, since it needs Text/CaretIndex) calling UpdateMentionSuggestions below. Empty
    // means the popup is closed - there's no separate "is it open" flag to fall out of sync with
    // this list.
    public ObservableCollection<string> MentionSuggestions { get; } = new();

    public bool HasMentionSuggestions => MentionSuggestions.Count > 0;

    // An opt-in "suggest relevant files" step, populated only when the user clicks
    // SuggestRelevantFilesCommand - never auto-injected. Separate from MentionSuggestions, which
    // is the @-trigger popup's own state and has different lifecycle (closes on every keystroke
    // outside a mention) and selection semantics (one pick closes it; here each suggestion can be
    // attached independently, or the whole list dismissed).
    public ObservableCollection<string> SuggestedRelevantFiles { get; } = new();

    public bool HasSuggestedRelevantFiles => SuggestedRelevantFiles.Count > 0;

    // The `@`-mention popup's file tree, cached per working directory (Prompt/MentionFileIndex).
    private readonly MentionFileIndex _mentionIndex = new();

    // Live "Xs" readout ticking while a run is in progress, and a post-run cost/token
    // summary once the CLI's final result line has been parsed.
    [ObservableProperty]
    private string elapsedTimeDisplay = string.Empty;

    [ObservableProperty]
    private string usageSummary = string.Empty;

    // One entry per completed read-only tool call during the current run,
    // cleared at the start of each run - same "Expander, visible only once non-empty" pattern
    // ExplorerViewModel.FileOverview uses, not a new control. Empty whenever
    // AgentToolsEnabled is off, since onToolActivity is then simply never invoked.
    public ObservableCollection<string> ToolActivityLog { get; } = new();

    public bool HasToolActivity => ToolActivityLog.Count > 0;

    // Lets the next run ask the CLI to resume this one's conversation instead of starting
    // a fresh one, so a follow-up prompt carries the prior turn's context. HasPreviousSession
    // gates the checkbox - there's nothing to continue until a run has actually returned a session
    // id, and a working directory change invalidates it (see OnWorkingDirectoryPathChanged), since
    // the CLI's session is scoped to the directory it ran in.
    [ObservableProperty]
    private bool continuePreviousConversation;

    [ObservableProperty]
    private bool hasPreviousSession;

    private string? _lastSessionId;

    // A live "~N tokens" estimate of the exact prompt BuildFullPromptAsync would send,
    // recomputed whenever something that feeds into it changes (text, working directory, preset/
    // depth, attachments) - so the user has a size sense before clicking Send, not just after.
    [ObservableProperty]
    private string estimatedTokenCountDisplay = string.Empty;

    // Guards against an older recompute's settings read finishing after a newer one and
    // overwriting EstimatedTokenCountDisplay with stale data - a real risk here (unlike most other
    // settings reads in this class) since typing triggers a recompute on every keystroke.
    private int _tokenEstimateVersion;

    // Lives only for the duration of one RunPromptAsync call, so CancelPromptCommand has
    // something to cancel and the run's own cleanup has something to dispose - null the rest of
    // the time (including CanCancelPrompt's guard) rather than relying solely on IsRunning, in case
    // a run finishes and clears it in the same moment the user clicks Cancel.
    private CancellationTokenSource? _runCancellationTokenSource;

    // The run's idle timeout and hard cap, kept apart from _runCancellationTokenSource so
    // RunPromptAsync's catch block can tell a timeout from a user-initiated cancel.
    private RunWatchdog? _watchdog;

    // Ticks ElapsedTimeDisplay once a second while a run is in progress.
    private IUiTimer? _elapsedTimer;

    private Stopwatch? _runStopwatch;

    private readonly IUiDispatcher _uiDispatcher;

    public PromptViewModel(ILlmRunner llmRunner, ILocalSettingsService localSettingsService, IFolderPickerService folderPickerService, IFilePickerService filePickerService, IPromptResultStore promptResultStore, IPromptTemplateProvider promptTemplateProvider, IRunSessionStore runSessionStore, ICodebaseIndexService codebaseIndexService, IWorkingDirectoryContext workingDirectoryContext, IUiDispatcher uiDispatcher, ILogger<PromptViewModel>? logger = null, PromptSessionOptions? sessionOptions = null)
    {
        // Set first: LoadSavedStateAsync below reads with these keys.
        _sessionOptions = sessionOptions ?? PromptSessionOptions.Spec;
        _promptSettingsKey = _sessionOptions.SettingsKeyPrefix + PromptSettingsKey;
        _contextPathsSettingsKey = _sessionOptions.SettingsKeyPrefix + ContextPathsSettingsKey;

        // specs/code-mode design §4: the Code session's prompt follows the project the flow opened
        // and never sets it (see OnWorkingDirectoryPathChanged).
        if (!_sessionOptions.OwnsWorkingDirectory)
        {
            workingDirectoryContext.Changed += path => WorkingDirectoryPath = path ?? string.Empty;
        }

        _uiDispatcher = uiDispatcher;
        _llmRunner = llmRunner;
        _localSettingsService = localSettingsService;
        _folderPickerService = folderPickerService;
        _filePickerService = filePickerService;
        _promptResultStore = promptResultStore;
        _composer = new PromptComposer(localSettingsService, promptTemplateProvider);
        _runSessionStore = runSessionStore;
        _codebaseIndexService = codebaseIndexService;
        _workingDirectoryContext = workingDirectoryContext;
        _logger = logger ?? NullLogger<PromptViewModel>.Instance;

        // ObservableCollection<T> doesn't go through an [ObservableProperty]'s On*Changed
        // hook, so attachments need their own recompute trigger here instead.
        AttachedPaths.CollectionChanged += (_, _) => UpdateEstimatedTokenCountDisplay();
        RecentWorkingDirectories.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRecentWorkingDirectories));
        ToolActivityLog.CollectionChanged += (_, _) => OnToolActivityChanged();
        MentionSuggestions.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMentionSuggestions));
        SuggestedRelevantFiles.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSuggestedRelevantFiles));

        // This used to run on every INavigationAware.OnNavigatedTo (the Prompt page
        // was re-entered on each navigation). Now that Compose is a singleton living inside the
        // always-docked Assistant panel rather than a page, there is no navigation event to hang
        // this off - it only ever needs to happen once, when the app starts.
        LoadSavedStateAsync();
    }

    // T9.2.3 (carried over from the removed INavigationAware.OnNavigatedTo): async void because
    // this is fire-and-forget from the constructor - wrapped so a corrupt settings file (the one
    // thing every ReadSettingAsync call here can actually throw on) is logged and reported via
    // StatusMessage rather than unwound unobserved.
    private async void LoadSavedStateAsync()
    {
        try
        {
            PromptText = await _localSettingsService.ReadSettingAsync<string>(_promptSettingsKey) ?? string.Empty;
            WorkingDirectoryPath = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory) ?? string.Empty;

            var savedTimeoutSeconds = await _localSettingsService.ReadSettingAsync<int>(TimeoutSecondsSettingsKey);
            TimeoutSeconds = savedTimeoutSeconds > 0 ? savedTimeoutSeconds : DefaultTimeoutSeconds;

            var savedPreset = await _localSettingsService.ReadSettingAsync<string>(PresetSettingsKey);
            SelectedPreset = Enum.TryParse<PromptPreset>(savedPreset, out var preset) ? preset : PromptPreset.General;

            var savedDepth = await _localSettingsService.ReadSettingAsync<string>(DepthSettingsKey);
            SelectedDepth = Enum.TryParse<TutorialDepth>(savedDepth, out var depth) ? depth : TutorialDepth.Standard;

            var savedContextPaths = await _localSettingsService.ReadSettingAsync<List<string>>(_contextPathsSettingsKey);
            AttachedPaths.Clear();
            foreach (var path in savedContextPaths ?? [])
            {
                AttachedPaths.Add(path);
            }

            StatusMessage = string.Empty;
            StatusSeverity = NotificationSeverity.Informational;

            // Newest-first (IRunSessionStore.ListSessions' own contract), same
            // Distinct()-keeps-most-recent approach as MainViewModel's Recent Projects.
            RecentWorkingDirectories.Clear();
            foreach (var path in _runSessionStore.ListSessions()
                .Select(session => session.WorkingDirectoryPath)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct()
                .Take(MaxRecentWorkingDirectories))
            {
                RecentWorkingDirectories.Add(path);
            }

            UpdateEstimatedTokenCountDisplay();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogError(ex, "Failed to load saved settings for the prompt panel.");
            StatusMessage = string.Format("Prompt_LoadSettingsFailed".Resolve(), ex.Message);
            StatusSeverity = NotificationSeverity.Error;
        }
    }

    // T7.2.3 (carried over from the removed INavigationAware.OnNavigatedTo's
    // PromptLaunchRequest branch): called directly by HistoryViewModel's Fork/Rerun now that
    // there's no navigation-parameter path to deliver it through. Re-run additionally sends it
    // immediately, same as if the user had clicked RunPromptCommand themselves, guarded by the
    // same CanRunPrompt the button itself respects.
    public void LoadLaunchRequest(PromptLaunchRequest request)
    {
        _launch = (request.Kind, request.Target);
        PromptText = request.PromptText;
        WorkingDirectoryPath = request.WorkingDirectoryPath;
        SetRequestSummary(request.SummaryTitle, request.SummaryItems);

        if (request.AutoRun && RunPromptCommand.CanExecute(null))
        {
            RunPromptCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task SavePromptAsync()
    {
        await _localSettingsService.SaveSettingAsync(_promptSettingsKey, PromptText);

        StatusMessage = "Prompt_Saved".Resolve();
        StatusSeverity = NotificationSeverity.Success;
    }

    [RelayCommand]
    private async Task BrowseWorkingDirectoryAsync()
    {
        var folder = await _folderPickerService.PickFolderAsync();

        if (folder != null)
        {
            WorkingDirectoryPath = folder;
            await _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, WorkingDirectoryPath);
        }
    }

    [RelayCommand]
    private async Task AddContextFilesAsync()
    {
        var files = await _filePickerService.PickFilesAsync();
        AddAttachedPaths(files);
        await SaveAttachedPathsAsync();
    }

    [RelayCommand]
    private async Task AddContextFolderAsync()
    {
        var folder = await _folderPickerService.PickFolderAsync();

        if (folder != null)
        {
            AddAttachedPaths([folder]);
            await SaveAttachedPathsAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveAttachedPath))]
    private async Task RemoveAttachedPathAsync()
    {
        if (SelectedAttachedPath is null)
        {
            return;
        }

        AttachedPaths.Remove(SelectedAttachedPath);
        SelectedAttachedPath = null;
        await SaveAttachedPathsAsync();
    }

    private bool CanRemoveAttachedPath() => SelectedAttachedPath is not null;

    private void AddAttachedPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!AttachedPaths.Contains(path))
            {
                AttachedPaths.Add(path);
            }
        }
    }

    private Task SaveAttachedPathsAsync() => _localSettingsService.SaveSettingAsync(_contextPathsSettingsKey, AttachedPaths.ToList());

    // Called by the view's code-behind on every keystroke once MentionTriggerDetector
    // says the caret is inside an `@mention`; no matches closes the popup.
    public void UpdateMentionSuggestions(string query)
    {
        MentionSuggestions.Clear();
        foreach (var match in _mentionIndex.FindMatches(WorkingDirectoryPath, query))
        {
            MentionSuggestions.Add(match);
        }
    }

    public void CloseMentionPopup() => MentionSuggestions.Clear();

    // The opt-in "suggest relevant files" step - ranks the working directory's
    // files against the current PromptText via ICodebaseIndexService (TF-IDF, not embeddings; see
    // TfIdfCodebaseIndexService) and lists them for the user to accept individually. Files already
    // attached are filtered out since suggesting them again would be noise, not news.
    [RelayCommand(CanExecute = nameof(CanSuggestRelevantFiles))]
    private async Task SuggestRelevantFilesAsync()
    {
        var alreadyAttached = AttachedPaths
            .Select(path => Path.GetFullPath(Path.Combine(WorkingDirectoryPath, path)))
            .ToHashSet();

        var matches = await _codebaseIndexService.FindRelevantFilesAsync(WorkingDirectoryPath, PromptText);

        SuggestedRelevantFiles.Clear();
        foreach (var match in matches)
        {
            var fullPath = Path.GetFullPath(Path.Combine(WorkingDirectoryPath, match.RelativePath));
            if (!alreadyAttached.Contains(fullPath))
            {
                SuggestedRelevantFiles.Add(match.RelativePath);
            }
        }
    }

    private bool CanSuggestRelevantFiles() => !string.IsNullOrWhiteSpace(WorkingDirectoryPath) && !string.IsNullOrWhiteSpace(PromptText);

    // Accepting one suggestion attaches it (same mechanism AttachMentionedFile already
    // uses) and removes just that entry - the rest of the list stays up so the user can accept
    // more than one without re-running the suggestion step.
    public void AttachSuggestedFile(string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(WorkingDirectoryPath, relativePath));
        AddAttachedPaths([fullPath]);
        _ = SaveAttachedPathsAsync();
        SuggestedRelevantFiles.Remove(relativePath);
    }

    [RelayCommand]
    private void DismissSuggestedRelevantFiles() => SuggestedRelevantFiles.Clear();

    // A faster entry point into the same attachment mechanism AddContextFilesAsync already
    // uses (dedup + persist), not a new one - the relative path (what the mention popup shows and
    // what gets inserted into the prompt text) is resolved against WorkingDirectoryPath to get the
    // absolute path AttachedPaths actually stores.
    public void AttachMentionedFile(string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(WorkingDirectoryPath, relativePath));
        AddAttachedPaths([fullPath]);
        _ = SaveAttachedPathsAsync();
        CloseMentionPopup();
    }

    [RelayCommand(CanExecute = nameof(CanRunPrompt))]
    private async Task RunPromptAsync()
    {
        if (!await _llmRunner.IsAvailableAsync())
        {
            // ILlmRunner now has two implementations behind LlmRunnerSelector, so this can no
            // longer assume it's specifically the CLI that's missing - could just as easily be a
            // blank Anthropic API key.
            StatusMessage = "Prompt_LlmRunnerNotAvailable".Resolve();
            StatusSeverity = NotificationSeverity.Error;
            return;
        }

        IsRunning = true;
        _output.Reset();
        _pacer.Reset();
        CliOutput = string.Empty;
        AgentOutputText = string.Empty;
        StreamProgressDisplay = string.Empty;
        UsageSummary = string.Empty;
        ToolActivityLog.Clear();
        StatusMessage = "Prompt_Running".Resolve();
        StatusSeverity = NotificationSeverity.Informational;

        _runCancellationTokenSource = new CancellationTokenSource();
        var watchdog = _watchdog = new RunWatchdog(TimeSpan.FromSeconds(TimeoutSeconds), _runCancellationTokenSource.Token);
        CancelPromptCommand.NotifyCanExecuteChanged();

        _runStopwatch = Stopwatch.StartNew();
        ElapsedTimeDisplay = "0s";
        var runStopwatch = _runStopwatch;
        _elapsedTimer = _uiDispatcher.CreateTimer(TimeSpan.FromSeconds(1), () => ElapsedTimeDisplay = $"{(int)runStopwatch.Elapsed.TotalSeconds}s");
        _elapsedTimer.Start();
        _outputTimer = _uiDispatcher.CreateTimer(LiveOutputPacer.Refresh, () => { if (_pacer.HasUnpushed && IsRunning) { PushLiveOutput(); } });
        _outputTimer.Start();

        try
        {
            var fullPrompt = await BuildFullPromptAsync();

            // Fires on a background thread as the CLI streams assistant text. Deltas are coalesced
            // into one UI post, and the page is updated at most every LiveOutputPacer.Refresh, so the UI
            // stays responsive under token-level streaming. The transcript is built incrementally
            // on this thread; the authoritative parse happens once, below, against the complete output.
            void OnTextDelta(string text)
            {
                watchdog.Progress();
                if (_output.Append(text))
                {
                    _uiDispatcher.Post(FlushPendingOutput);
                }
            }

            // Fires once per completed read-only tool call, on the same
            // background thread as OnTextDelta above - same UI-thread marshaling requirement.
            void OnToolActivity(string description)
            {
                watchdog.Progress();
                if (_output.AppendActivity(description))
                {
                    _uiDispatcher.Post(FlushPendingOutput);
                }

                _uiDispatcher.Post(() => ToolActivityLog.Add(description));
            }

            // Both this attempt and its retry below are the same logical turn, so they
            // resume from the same prior session (if any) rather than the retry starting its own.
            // A spec draft never resumes: it is self-contained, and an earlier Build conversation
            // would only make it slower.
            var resumeSessionId = ContinuePreviousConversation && _launch.Kind != RunKind.SpecDraft ? _lastSessionId : null;

            IsSignInProblem = false;
            var result = await _llmRunner.RunPromptAsync(fullPrompt, WorkingDirectoryPath, OnTextDelta, OnToolActivity, resumeSessionId, watchdog.Token);
            StructuredParseResult? parseResult = null;

            if (result.Success)
            {
                parseResult = StructuredResponseParser.Parse(result.Output, WorkingDirectoryPath);

                // One retry, feeding the schema validation error back to the model, before
                // settling for the markdown fallback. A failed retry call (cancelled, CLI
                // error) keeps the original attempt's already-fallback-parsed result rather than
                // discarding it for an error state.
                if (parseResult.UsedFallback && parseResult.ValidationError is not null)
                {
                    var retryPrompt = PromptComposer.RetryPrompt(fullPrompt, parseResult.ValidationError);
                    _output.StartRetry("Prompt_LiveOutputRetry".Resolve());
                    watchdog.Progress();

                    var retryResult = await _llmRunner.RunPromptAsync(retryPrompt, WorkingDirectoryPath, OnTextDelta, OnToolActivity, resumeSessionId, watchdog.Token);

                    if (retryResult.Success)
                    {
                        result = result.CombinedWith(retryResult);
                        parseResult = StructuredResponseParser.Parse(retryResult.Output, WorkingDirectoryPath);
                    }
                }
            }

            // Captured regardless of ContinuePreviousConversation, so checking the box
            // right after this run (to continue it) has a session id ready to resume from. A spec
            // draft's session isn't kept: continuing it from the Prompt page would make no sense.
            if (_launch.Kind != RunKind.SpecDraft)
            {
                _lastSessionId = result.SessionId ?? _lastSessionId;
                HasPreviousSession = _lastSessionId is not null;
            }

            _output.Discard();
            CliOutput = result.Success || string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? result.Output
                : result.ErrorMessage;
            AgentOutputText = result.Success ? parseResult!.Response.Tutorial : CliOutput;

            UsageSummary = UsageFormatter.Format(result.TotalCostUsd, result.InputTokens, result.OutputTokens, result.DurationMs);
            ReportRunFinished(result);

            if (result.Success)
            {
                var parsed = parseResult!.Response;
                _promptResultStore.SetResult(parsed.Tutorial, parsed.Files, WorkingDirectoryPath, result.SessionId, parsed.CompletedTasks, _launch.Target);

                var completionMessage = parsed.Files.Count > 0
                    ? string.Format("Prompt_RunCompletedWithFiles".Resolve(), parsed.Files.Count)
                    : "Prompt_RunCompleted".Resolve();

                StatusMessage = parseResult.UsedFallback
                    ? completionMessage + " " + "Prompt_FallbackParseNotice".Resolve()
                    : completionMessage;
                StatusSeverity = NotificationSeverity.Success;
            }
            else
            {
                StatusMessage = string.Format("Prompt_RunFailed".Resolve(), result.ExitCode);
                StatusSeverity = NotificationSeverity.Error;
                ReportSignInProblem(result);
            }

            // Persist this run (the prompt actually sent, its raw output, the parsed
            // files/selections currently in IPromptResultStore, and the apply log so far) now that
            // it has reached a terminal success/failure state - not for a cancelled run or one that
            // threw before producing a CLI result (caught below), since there's nothing meaningful
            // to persist for those. fullPrompt (not the retry prompt) and result.Output (the retry's
            // output, if a retry happened - CombinedWith already folded that in) are used so the
            // persisted record matches exactly what was actually sent and what actually got parsed.
            // PromptText (not fullPrompt) is also kept as RunSession.UserPromptText, for T7.2.3's
            // re-run/fork to reload into this same text box without it being sent through the
            // instruction template a second time.
            _runSessionStore.RecordRun(fullPrompt, result.Output, PromptText, _launch.Kind);
        }
        catch (OperationCanceledException)
        {
            // The user's cancel and both time limits funnel into the same token, so the
            // watchdog says which one fired.
            if (watchdog.TimedOut)
            {
                var limitSeconds = watchdog.HitCap ? TimeoutSeconds * RunWatchdog.MaxRunMultiplier : TimeoutSeconds;
                StatusMessage = string.Format((watchdog.HitCap ? "Prompt_RunHitCap" : "Prompt_RunTimedOut").Resolve(), limitSeconds);
                _logger.LogWarning("A {Kind} run was stopped after {ElapsedSeconds:0}s: {Reason} ({LimitSeconds}s).",
                    _launch.Kind, runStopwatch.Elapsed.TotalSeconds, watchdog.HitCap ? "overall limit reached" : "no output from the agent", limitSeconds);
            }
            else
            {
                StatusMessage = "Prompt_RunCancelled".Resolve();
            }

            StatusSeverity = NotificationSeverity.Warning;

            // Keep what the agent had said so far on screen, including the last few deltas.
            AgentOutputText = _output.TranscriptTail(LiveOutputPacer.MaxShownChars);
        }
        catch (Exception ex)
        {
            // Deliberately broad, not narrowed to specific exception types: this wraps an
            // entire external CLI invocation plus JSON parsing of whatever it returned, and neither
            // of those has an enumerable closed set of exception types worth special-casing - a
            // user-facing status message and a log entry matter more here than which exception type
            // it happened to be.
            _logger.LogError(ex, "Prompt run failed.");
            StatusMessage = string.Format("Prompt_RunError".Resolve(), ex.Message);
            StatusSeverity = NotificationSeverity.Error;
        }
        finally
        {
            IsRunning = false;
            _runCancellationTokenSource?.Dispose();
            _runCancellationTokenSource = null;
            _watchdog?.Dispose();
            _watchdog = null;

            // A launch request's kind and target apply to the run it launched, not to whatever the user
            // types and sends next.
            _launch = default;
            _elapsedTimer?.Stop();
            _elapsedTimer = null;
            _outputTimer?.Stop();
            _outputTimer = null;
            _runStopwatch = null;
            CancelPromptCommand.NotifyCanExecuteChanged();
        }
    }

    private void FlushPendingOutput()
    {
        var (chunk, _) = _output.TakePending();

        // A flush can land after the run finished and CliOutput was set to the final output.
        if (!IsRunning)
        {
            return;
        }

        if (_pacer.Add(chunk))
        {
            PushLiveOutput();
        }
    }

    private void PushLiveOutput()
    {
        if (_pacer.TakeForPush() is { } raw)
        {
            CliOutput = raw;
            StreamProgressDisplay = string.Format("Prompt_StreamProgress".Resolve(), raw.Length);
        }

        AgentOutputText = _output.TranscriptTail(LiveOutputPacer.MaxShownChars);
    }

    [RelayCommand(CanExecute = nameof(CanCancelPrompt))]
    private void CancelPrompt() => _runCancellationTokenSource?.Cancel();

    // The exact string a run sends - shared with the live token estimate.
    // A spec draft leaves out the Prompt page's preset, depth and attached files (they're for Build
    // runs and only made drafts slower) and asks for the document without a tutorial walkthrough.
    private Task<string> BuildFullPromptAsync() => _launch.Kind == RunKind.SpecDraft
        ? _composer.BuildAsync(PromptText + SpecDraftResponseNote, WorkingDirectoryPath, PromptPreset.General, TutorialDepth.Standard, [])
        : _composer.BuildAsync(PromptText, WorkingDirectoryPath, SelectedPreset, SelectedDepth, AttachedPaths);

    // Each "steps" snippet repeats part of the document, so a full walkthrough roughly doubles what
    // the agent has to write. The spec pages only use the document itself.
    internal const string SpecDraftResponseNote =
        "\n\nThe app shows only the document from this run, not a tutorial. Keep \"tutorial\" to one or two " +
        "sentences, leave \"steps\" out, and keep any edit's \"explanation\" to one sentence.";

    private bool CanRunPrompt() => !IsRunning && !string.IsNullOrWhiteSpace(PromptText);

    private bool CanCancelPrompt() => _runCancellationTokenSource is not null;

    partial void OnPromptTextChanged(string value)
    {
        RunPromptCommand.NotifyCanExecuteChanged();
        SuggestRelevantFilesCommand.NotifyCanExecuteChanged();
        UpdateEstimatedTokenCountDisplay();
    }

    partial void OnIsRunningChanged(bool value)
    {
        RunPromptCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowAgentOutput));
    }

    partial void OnTimeoutSecondsChanged(int value) => _localSettingsService.SaveSettingAsync(TimeoutSecondsSettingsKey, value);

    partial void OnWorkingDirectoryPathChanged(string value)
    {
        // A resumed CLI session is scoped to the directory it ran in, so switching
        // directories invalidates whatever conversation was in progress.
        _lastSessionId = null;
        HasPreviousSession = false;
        ContinuePreviousConversation = false;
        _mentionIndex.Invalidate();
        SuggestedRelevantFiles.Clear();
        SuggestRelevantFilesCommand.NotifyCanExecuteChanged();
        UpdateEstimatedTokenCountDisplay();

        // Tells RunPanelViewModel's toolbar/output strip - a DI
        // singleton with no page-navigation lifecycle of its own - which working directory to
        // detect Run configurations for. Fires on every change, including the initial load from
        // settings in OnNavigatedTo below, which is also how the toolbar learns the saved working
        // directory on first launch without needing to visit this page.
        if (_sessionOptions.OwnsWorkingDirectory)
        {
            _workingDirectoryContext.SetCurrent(value);
        }
    }

    partial void OnSelectedPresetChanged(PromptPreset value)
    {
        _localSettingsService.SaveSettingAsync(PresetSettingsKey, value.ToString());
        UpdateEstimatedTokenCountDisplay();
    }

    partial void OnSelectedDepthChanged(TutorialDepth value)
    {
        _localSettingsService.SaveSettingAsync(DepthSettingsKey, value.ToString());
        UpdateEstimatedTokenCountDisplay();
    }

    partial void OnSelectedAttachedPathChanged(string? value) => RemoveAttachedPathCommand.NotifyCanExecuteChanged();

    // Picking a recent working directory switches to it immediately and persists it the
    // same way BrowseWorkingDirectoryAsync does, then clears the selection back to null so the
    // dropdown returns to its placeholder rather than appearing permanently "stuck" on one entry.
    partial void OnSelectedRecentWorkingDirectoryChanged(string? value)
    {
        if (value is null)
        {
            return;
        }

        WorkingDirectoryPath = value;
        _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, WorkingDirectoryPath);
        SelectedRecentWorkingDirectory = null;
    }

    private async void UpdateEstimatedTokenCountDisplay()
    {
        try
        {
            var version = ++_tokenEstimateVersion;
            var fullPrompt = await BuildFullPromptAsync();
            if (version != _tokenEstimateVersion)
            {
                // A newer change (another keystroke, another attachment) started its own recompute
                // after this one - let that one's result win instead of overwriting it with ours.
                return;
            }

            EstimatedTokenCountDisplay = string.Format(
                "Prompt_EstimatedTokenCount".Resolve(), TokenEstimator.EstimateTokenCount(fullPrompt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // async void (fired from property/collection change handlers), so nothing above can
            // observe a failure: an unreadable attachment just leaves the last estimate showing.
            _logger.LogWarning(ex, "Couldn't build the prompt to estimate its token count.");
        }
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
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

    // The instructions prepended to every prompt sent to Claude Code used to live here as a
    // hard-coded const; now it's Paarde.Core/Prompts/TutorialInstructionPromptV1.txt,
    // loaded through IPromptTemplateProvider so the schema contract can change (a new versioned
    // .txt file) without touching this ViewModel, and so T5.3.2 can later let a user override it
    // from Settings behind the same interface. The response contract is a single JSON object
    // (Paarde.Core.Models.ClaudeJsonResponse) instead of markdown headers, parsed by
    // Paarde.Core.Helpers.ClaudeJsonResponseParser; the old markdown parser
    // (ClaudeResponseParser) is kept only as a last-resort fallback via
    // StructuredResponseParser.
    private const string RetryInstructionSuffix =
        "\n\nYour previous response could not be parsed: {0}\n\nRespond again with ONLY a single corrected JSON object matching the schema above - no markdown fences, no commentary.";

    private readonly ILlmRunner _llmRunner;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IFolderPickerService _folderPickerService;
    private readonly IFilePickerService _filePickerService;
    private readonly IPromptResultStore _promptResultStore;
    private readonly IPromptTemplateProvider _promptTemplateProvider;
    private readonly IRunSessionStore _runSessionStore;

    // What the next run is for (set by LoadLaunchRequest); recorded with the session.
    private RunKind _runKind = RunKind.Build;
    private readonly ICodebaseIndexService _codebaseIndexService;
    private readonly IWorkingDirectoryContext _workingDirectoryContext;
    private readonly ILogger<PromptViewModel> _logger;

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

    // Text deltas arrive on a background thread, often many per UI frame. They're buffered here
    // and flushed into CliOutput by a single pending UI post, so a burst of tokens costs one
    // string rebuild and one TextBox relayout instead of one per token.
    private readonly object _pendingOutputLock = new();
    private readonly StringBuilder _pendingOutput = new();
    private bool _outputFlushPosted;

    // Raw characters received so far this run, and where the current attempt (the first try, or
    // the schema-retry) starts within them - both guarded by _pendingOutputLock so a retry's
    // boundary lines up exactly with the deltas around it.
    private int _rawOutputLength;
    private int _attemptStart;

    // UI-thread state for pulling the readable field out of CliOutput as it grows.
    private static readonly string[] ReadableFieldKeys = ["tutorial", "answer"];
    private int _extractAttemptStart;
    private int _extractScanFrom;
    private int _extractValueStart = -1;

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
    // files are skipped when building the prompt (see BuildContextFilesBlock) rather than failing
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

    // Built lazily from WorkingDirectoryPath (same FileTreeBuilder walk Explorer uses, so
    // gitignored/`.git` entries never show up as mention candidates) and cached across keystrokes -
    // invalidated only when WorkingDirectoryPath itself changes (see OnWorkingDirectoryPathChanged),
    // not on every suggestion request, since re-walking the tree per keystroke would make typing
    // feel laggy on a large repo.
    private FileTreeEntry? _cachedMentionFileTree;
    private string? _cachedMentionFileTreeWorkingDirectory;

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

    // Cancels independently of _runCancellationTokenSource so RunPromptAsync's catch block
    // can tell *why* the run stopped - checking which of the two sources actually requested
    // cancellation - rather than guessing from a single shared token.
    private CancellationTokenSource? _timeoutCancellationTokenSource;

    // Ticks ElapsedTimeDisplay once a second while a run is in progress.
    private IUiTimer? _elapsedTimer;

    private Stopwatch? _runStopwatch;

    private readonly IUiDispatcher _uiDispatcher;

    public PromptViewModel(ILlmRunner llmRunner, ILocalSettingsService localSettingsService, IFolderPickerService folderPickerService, IFilePickerService filePickerService, IPromptResultStore promptResultStore, IPromptTemplateProvider promptTemplateProvider, IRunSessionStore runSessionStore, ICodebaseIndexService codebaseIndexService, IWorkingDirectoryContext workingDirectoryContext, IUiDispatcher uiDispatcher, ILogger<PromptViewModel>? logger = null)
    {
        _uiDispatcher = uiDispatcher;
        _llmRunner = llmRunner;
        _localSettingsService = localSettingsService;
        _folderPickerService = folderPickerService;
        _filePickerService = filePickerService;
        _promptResultStore = promptResultStore;
        _promptTemplateProvider = promptTemplateProvider;
        _runSessionStore = runSessionStore;
        _codebaseIndexService = codebaseIndexService;
        _workingDirectoryContext = workingDirectoryContext;
        _logger = logger ?? NullLogger<PromptViewModel>.Instance;

        // ObservableCollection<T> doesn't go through an [ObservableProperty]'s On*Changed
        // hook, so attachments need their own recompute trigger here instead.
        AttachedPaths.CollectionChanged += (_, _) => UpdateEstimatedTokenCountDisplay();
        RecentWorkingDirectories.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRecentWorkingDirectories));
        ToolActivityLog.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasToolActivity));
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
            PromptText = await _localSettingsService.ReadSettingAsync<string>(PromptSettingsKey) ?? string.Empty;
            WorkingDirectoryPath = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory) ?? string.Empty;

            var savedTimeoutSeconds = await _localSettingsService.ReadSettingAsync<int>(TimeoutSecondsSettingsKey);
            TimeoutSeconds = savedTimeoutSeconds > 0 ? savedTimeoutSeconds : DefaultTimeoutSeconds;

            var savedPreset = await _localSettingsService.ReadSettingAsync<string>(PresetSettingsKey);
            SelectedPreset = Enum.TryParse<PromptPreset>(savedPreset, out var preset) ? preset : PromptPreset.General;

            var savedDepth = await _localSettingsService.ReadSettingAsync<string>(DepthSettingsKey);
            SelectedDepth = Enum.TryParse<TutorialDepth>(savedDepth, out var depth) ? depth : TutorialDepth.Standard;

            var savedContextPaths = await _localSettingsService.ReadSettingAsync<List<string>>(ContextPathsSettingsKey);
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
        _runKind = request.Kind;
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
        await _localSettingsService.SaveSettingAsync(PromptSettingsKey, PromptText);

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

    private Task SaveAttachedPathsAsync() => _localSettingsService.SaveSettingAsync(ContextPathsSettingsKey, AttachedPaths.ToList());

    // Called by the view's code-behind on every keystroke once MentionTriggerDetector
    // says the caret is inside an `@mention` - a null/blank WorkingDirectoryPath (nothing to
    // search) or a missing directory (stale/typo'd path) just closes the popup rather than
    // throwing, since there's no set of candidate files to show either way.
    public void UpdateMentionSuggestions(string query)
    {
        if (string.IsNullOrWhiteSpace(WorkingDirectoryPath) || !Directory.Exists(WorkingDirectoryPath))
        {
            MentionSuggestions.Clear();
            return;
        }

        if (_cachedMentionFileTree is null || _cachedMentionFileTreeWorkingDirectory != WorkingDirectoryPath)
        {
            _cachedMentionFileTree = FileTreeBuilder.Build(WorkingDirectoryPath);
            _cachedMentionFileTreeWorkingDirectory = WorkingDirectoryPath;
        }

        var matches = FileMentionMatcher.FindMatches(_cachedMentionFileTree, query);

        MentionSuggestions.Clear();
        foreach (var match in matches)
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
        lock (_pendingOutputLock)
        {
            _pendingOutput.Clear();
            _outputFlushPosted = false;
            _rawOutputLength = 0;
            _attemptStart = 0;
        }

        _extractAttemptStart = 0;
        _extractScanFrom = 0;
        _extractValueStart = -1;
        CliOutput = string.Empty;
        AgentOutputText = string.Empty;
        StreamProgressDisplay = string.Empty;
        UsageSummary = string.Empty;
        ToolActivityLog.Clear();
        StatusMessage = "Prompt_Running".Resolve();
        StatusSeverity = NotificationSeverity.Informational;

        _runCancellationTokenSource = new CancellationTokenSource();
        _timeoutCancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        CancelPromptCommand.NotifyCanExecuteChanged();

        _runStopwatch = Stopwatch.StartNew();
        ElapsedTimeDisplay = "0s";
        var runStopwatch = _runStopwatch;
        _elapsedTimer = _uiDispatcher.CreateTimer(TimeSpan.FromSeconds(1), () => ElapsedTimeDisplay = $"{(int)runStopwatch.Elapsed.TotalSeconds}s");
        _elapsedTimer.Start();

        using var linkedCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(
            _runCancellationTokenSource.Token, _timeoutCancellationTokenSource.Token);

        try
        {
            var fullPrompt = await BuildFullPromptAsync();

            // Fires on a background thread as the CLI streams assistant text. Deltas are buffered
            // and coalesced into one UI post (see _pendingOutput) so the live output panel stays
            // responsive under token-level streaming. No parsing happens per delta (that used to
            // freeze the UI on long responses); the authoritative parse still happens once, below,
            // via StructuredResponseParser against the complete output.
            void OnTextDelta(string text)
            {
                lock (_pendingOutputLock)
                {
                    _pendingOutput.Append(text);
                    _rawOutputLength += text.Length;
                    if (_outputFlushPosted)
                    {
                        return;
                    }

                    _outputFlushPosted = true;
                }

                _uiDispatcher.Post(FlushPendingOutput);
            }

            // Fires once per completed read-only tool call, on the same
            // background thread as OnTextDelta above - same UI-thread marshaling requirement.
            void OnToolActivity(string description) => _uiDispatcher.Post(() => ToolActivityLog.Add(description));

            // Both this attempt and its retry below are the same logical turn, so they
            // resume from the same prior session (if any) rather than the retry starting its own.
            var resumeSessionId = ContinuePreviousConversation ? _lastSessionId : null;

            var result = await _llmRunner.RunPromptAsync(fullPrompt, WorkingDirectoryPath, OnTextDelta, OnToolActivity, resumeSessionId, linkedCancellationTokenSource.Token);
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
                    var retryPrompt = fullPrompt + string.Format(RetryInstructionSuffix, parseResult.ValidationError);
                    lock (_pendingOutputLock)
                    {
                        _attemptStart = _rawOutputLength;
                    }

                    var retryResult = await _llmRunner.RunPromptAsync(retryPrompt, WorkingDirectoryPath, OnTextDelta, OnToolActivity, resumeSessionId, linkedCancellationTokenSource.Token);

                    if (retryResult.Success)
                    {
                        result = CombineUsage(result, retryResult);
                        parseResult = StructuredResponseParser.Parse(retryResult.Output, WorkingDirectoryPath);
                    }
                }
            }

            // Captured regardless of ContinuePreviousConversation, so checking the box
            // right after this run (to continue it) has a session id ready to resume from.
            _lastSessionId = result.SessionId ?? _lastSessionId;
            HasPreviousSession = _lastSessionId is not null;

            DiscardPendingOutput();
            CliOutput =result.Success || string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? result.Output
                : result.ErrorMessage;
            AgentOutputText = result.Success ? parseResult!.Response.Tutorial : CliOutput;

            if (result.TotalCostUsd.HasValue)
            {
                UsageSummary = string.Format(
                    "Prompt_UsageSummary".Resolve(),
                    result.TotalCostUsd.Value,
                    result.InputTokens ?? 0,
                    result.OutputTokens ?? 0,
                    (result.DurationMs ?? 0) / 1000.0);
            }

            if (result.Success)
            {
                var parsed = parseResult!.Response;
                _promptResultStore.SetResult(parsed.Tutorial, parsed.Files, WorkingDirectoryPath, result.SessionId, parsed.CompletedTasks);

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
            }

            // Persist this run (the prompt actually sent, its raw output, the parsed
            // files/selections currently in IPromptResultStore, and the apply log so far) now that
            // it has reached a terminal success/failure state - not for a cancelled run or one that
            // threw before producing a CLI result (caught below), since there's nothing meaningful
            // to persist for those. fullPrompt (not the retry prompt) and result.Output (the retry's
            // output, if a retry happened - CombineUsage already folded that in) are used so the
            // persisted record matches exactly what was actually sent and what actually got parsed.
            // PromptText (not fullPrompt) is also kept as RunSession.UserPromptText, for T7.2.3's
            // re-run/fork to reload into this same text box without it being sent through the
            // instruction template a second time.
            _runSessionStore.RecordRun(fullPrompt, result.Output, PromptText, _runKind);
        }
        catch (OperationCanceledException)
        {
            // Both sources funnel into the same linked token, so the only way to tell a timeout
            // apart from a user-initiated cancel is which underlying source actually
            // requested it.
            StatusMessage = _timeoutCancellationTokenSource.IsCancellationRequested
                ? string.Format("Prompt_RunTimedOut".Resolve(), TimeoutSeconds)
                : "Prompt_RunCancelled".Resolve();
            StatusSeverity = NotificationSeverity.Warning;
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
            _timeoutCancellationTokenSource?.Dispose();
            _timeoutCancellationTokenSource = null;
            _elapsedTimer?.Stop();
            _elapsedTimer = null;
            _runStopwatch = null;
            CancelPromptCommand.NotifyCanExecuteChanged();
        }
    }

    private void FlushPendingOutput()
    {
        string chunk;
        int attemptStart;
        lock (_pendingOutputLock)
        {
            chunk = _pendingOutput.ToString();
            _pendingOutput.Clear();
            _outputFlushPosted = false;
            attemptStart = _attemptStart;
        }

        // A flush can land after the run finished and CliOutput was set to the final output.
        if (chunk.Length == 0 || !IsRunning)
        {
            return;
        }

        CliOutput += chunk;
        StreamProgressDisplay = string.Format("Prompt_StreamProgress".Resolve(), CliOutput.Length);
        UpdateAgentOutputFromStream(attemptStart);
    }

    // Shows the readable field of the response streaming in. A schema-retry starts a fresh JSON
    // object, so the search restarts at that attempt; until the retry's own field arrives the
    // first attempt's text stays on screen rather than blanking.
    private void UpdateAgentOutputFromStream(int attemptStart)
    {
        if (attemptStart != _extractAttemptStart)
        {
            _extractAttemptStart = attemptStart;
            _extractScanFrom = attemptStart;
            _extractValueStart = -1;
        }

        var raw = CliOutput;
        if (_extractValueStart < 0)
        {
            _extractValueStart = StreamingJsonFieldReader.FindStringValueStart(raw, _extractScanFrom, ReadableFieldKeys);
            if (_extractValueStart < 0)
            {
                // Back off a little so a key split across two flushes is still found next time.
                _extractScanFrom = Math.Max(_extractAttemptStart, raw.Length - 64);
                return;
            }
        }

        AgentOutputText = StreamingJsonFieldReader.DecodePartialString(raw, _extractValueStart);
    }

    private void DiscardPendingOutput()
    {
        lock (_pendingOutputLock)
        {
            _pendingOutput.Clear();
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelPrompt))]
    private void CancelPrompt() => _runCancellationTokenSource?.Cancel();

    // T5.1.2's retry is a second full LLM call, so cost/token/duration reporting has to add
    // both calls together rather than silently reporting only the retry's - otherwise a schema-failure
    // retry would under-report what the run actually spent.
    private static LlmRunResult CombineUsage(LlmRunResult original, LlmRunResult retry) => new()
    {
        Success = retry.Success,
        Output = retry.Output,
        ErrorMessage = retry.ErrorMessage,
        ExitCode = retry.ExitCode,
        TotalCostUsd = SumNullable(original.TotalCostUsd, retry.TotalCostUsd),
        DurationMs = SumNullable(original.DurationMs, retry.DurationMs),
        InputTokens = SumNullable(original.InputTokens, retry.InputTokens),
        OutputTokens = SumNullable(original.OutputTokens, retry.OutputTokens),
        SessionId = retry.SessionId ?? original.SessionId,
    };

    // The exact string that would be sent to the LLM - shared by RunPromptAsync and the
    // live token estimate (UpdateEstimatedTokenCount) so the estimate can't drift from what a run
    // actually sends.
    private async Task<string> BuildFullPromptAsync()
    {
        // Read fresh on every call (not cached on OnNavigatedTo) so a change made on the
        // Settings page takes effect immediately - same rationale as ClaudeCliOptionsProvider
        // reading its settings fresh on every call.
        var instructionTemplateOverride = await _localSettingsService.ReadSettingAsync<string>(PromptTemplateSettingsKeys.Override);
        var instructionTemplate = string.IsNullOrWhiteSpace(instructionTemplateOverride)
            ? _promptTemplateProvider.GetTutorialInstructionPrompt()
            : instructionTemplateOverride;

        // preset/depth guidance is additive to whatever the effective preamble is (default
        // or user-overridden) - it's extra instruction text, not schema, so it applies the same way
        // regardless of where the preamble came from.
        var presetInstruction = _promptTemplateProvider.GetPresetInstruction(SelectedPreset);
        var depthInstruction = _promptTemplateProvider.GetDepthInstruction(SelectedDepth);
        var extraInstructions = string.Concat(
            string.IsNullOrEmpty(presetInstruction) ? string.Empty : "\n\n" + presetInstruction,
            string.IsNullOrEmpty(depthInstruction) ? string.Empty : "\n\n" + depthInstruction);

        // User-attached files/folders, embedded ahead of the user's own prompt text so the
        // model has their content before reading what to do with it.
        var contextFilesBlock = BuildContextFilesBlock(AttachedPaths);

        var fullPrompt = instructionTemplate + extraInstructions + contextFilesBlock + "\n\n" + PromptText;

        if (!string.IsNullOrWhiteSpace(WorkingDirectoryPath))
        {
            fullPrompt += $"\n\nThe working directory is: {WorkingDirectoryPath}";
        }

        return fullPrompt;
    }

    // A folder attachment is expanded to the files directly inside it (non-recursive, see
    // AttachedPaths' own comment); a file attachment is used as-is. A file that can't be read as
    // text (binary, permissions, deleted since being attached) is skipped rather than failing the
    // whole run - folder attachment in particular can easily pick up a non-text file alongside the
    // ones that matter. Returns "" (no header) if nothing could be read.
    private static string BuildContextFilesBlock(IEnumerable<string> attachedPaths)
    {
        var filePaths = attachedPaths.SelectMany(path => Directory.Exists(path)
            ? Directory.EnumerateFiles(path)
            : File.Exists(path) ? [path] : Enumerable.Empty<string>());

        var block = new StringBuilder();

        foreach (var filePath in filePaths)
        {
            string content;

            try
            {
                content = File.ReadAllText(filePath);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            block.Append($"\n\n--- {filePath} ---\n{content}");
        }

        return block.Length > 0 ? "\n\nAdditional context files:" + block : string.Empty;
    }

    private static double? SumNullable(double? a, double? b) => a.HasValue || b.HasValue ? (a ?? 0) + (b ?? 0) : null;

    private static long? SumNullable(long? a, long? b) => a.HasValue || b.HasValue ? (a ?? 0) + (b ?? 0) : null;

    private static int? SumNullable(int? a, int? b) => a.HasValue || b.HasValue ? (a ?? 0) + (b ?? 0) : null;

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
        _cachedMentionFileTree = null;
        SuggestedRelevantFiles.Clear();
        SuggestRelevantFilesCommand.NotifyCanExecuteChanged();
        UpdateEstimatedTokenCountDisplay();

        // Tells RunPanelViewModel's toolbar/output strip - a DI
        // singleton with no page-navigation lifecycle of its own - which working directory to
        // detect Run configurations for. Fires on every change, including the initial load from
        // settings in OnNavigatedTo below, which is also how the toolbar learns the saved working
        // directory on first launch without needing to visit this page.
        _workingDirectoryContext.SetCurrent(value);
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

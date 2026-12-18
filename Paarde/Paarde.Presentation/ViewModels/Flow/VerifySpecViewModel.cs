using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/spec-closed-loop T25 (R4.1–R4.7, R4.10): the Test step's Verify card. Its items come from
// VerificationPlan over the Trace tab's trace and scan, the Test step's last check run, the agent's
// verdicts (kept for the session) and the user's (kept in spec.json).
public sealed partial class VerifySpecViewModel : ObservableObject
{
    public const string BasedOnChecksText = "Tested is based on the last check run passing as a whole.";

    private readonly TraceViewModel _trace;
    private readonly IVerifyAgent _agent;
    private readonly ICloseSpecDialog? _dialog;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly Dictionary<string, AgentVerdict> _agentVerdicts = new(StringComparer.OrdinalIgnoreCase);
    private SpecWorkspaceViewModel? _workspace;
    private string? _agentRunId;
    private CancellationTokenSource? _askCancellation;

    public VerifySpecViewModel(TraceViewModel trace, IVerifyAgent agent, ICloseSpecDialog? dialog = null,
        TimeProvider? time = null, ILogger<VerifySpecViewModel>? logger = null)
    {
        _trace = trace;
        _agent = agent;
        _dialog = dialog;
        _time = time ?? TimeProvider.System;
        _logger = logger ?? NullLogger<VerifySpecViewModel>.Instance;
        trace.Rebuilt += (_, _) => Rebuild();
        Rebuild();
    }

    public ObservableCollection<VerifyItemViewModel> Items { get; } = [];

    // R4.1: a spec folder with a task list; single documents can't be closed.
    [ObservableProperty]
    private bool isAvailable;

    [ObservableProperty]
    private int openTaskCount;

    [ObservableProperty]
    private string? openTasksWarning;

    // Set by the Test step after each check run (T21).
    [ObservableProperty]
    private CheckRunSummary? checkRun;

    partial void OnCheckRunChanged(CheckRunSummary? value) => Rebuild();

    [ObservableProperty]
    private string checkRunText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskAgentCommand), nameof(CancelAskCommand), nameof(CloseCommand), nameof(CloseWithExceptionsCommand))]
    private bool isAsking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAgentError), nameof(AskAgentLabel))]
    private string? agentError;

    public bool HasAgentError => AgentError is not null;

    // R4.5: a failed run offers Try again.
    public string AskAgentLabel => HasAgentError ? "Try again" : "Ask the agent to verify";

    [ObservableProperty]
    private string? agentStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClose))]
    private string? closeBlockedReason;

    public bool CanClose => IsAvailable && CloseBlockedReason is null;

    // Why Close with exceptions can't close yet (a missing note); null when it can.
    [ObservableProperty]
    private string? exceptionsBlockedReason;

    [ObservableProperty]
    private bool hasOpenItems;

    [ObservableProperty]
    private string? closedText;

    [ObservableProperty]
    private string? closeError;

    public IEnumerable<VerifyItemViewModel> OpenItems => Items.Where(i => i.IsOpen);

    [RelayCommand(CanExecute = nameof(CanAskAgent))]
    private async Task AskAgentAsync()
    {
        if (_workspace is not { } ws || _trace.ProjectRoot is not { } root || RequirementsIndexOf(ws) is not { } index)
        {
            return;
        }

        var items = Items.Where(i => i.Evidence != EvidenceKind.Tested).Select(i => i.Item).ToList();
        var asked = new HashSet<string>(items.Select(i => i.Id), StringComparer.OrdinalIgnoreCase);
        IsAsking = true;
        AgentError = null;
        AgentStatus = $"Asking the agent about {items.Count} item{(items.Count == 1 ? "" : "s")}…";
        _askCancellation = new CancellationTokenSource();
        try
        {
            var trace = _trace.Trace;
            var requests = VerifyPrompt.FilesFor(items, trace, _trace.Mentions);
            var files = await Task.Run(() => ReadFiles(root, requests));
            var prompt = VerifyPrompt.Build(ws.Spec.Name, items, trace, files);
            var result = await _agent.RunAsync(prompt, root, $"Verify {ws.Spec.Name}", _askCancellation.Token);
            if (result.Cancelled)
            {
                AgentStatus = "Stopped. The statuses are as they were.";
                return;
            }

            // R4.5: a failed or unusable run leaves the statuses as they were.
            var parsed = result.Error is null ? VerifyResponseParser.Parse(result.Output, asked) : null;
            var error = result.Error ?? parsed!.Error;
            if (error is not null)
            {
                AgentError = error;
                AgentStatus = null;
                return;
            }

            foreach (var reason in parsed!.Dropped)
            {
                _logger.LogInformation("Dropped part of the verify answer: {Reason}", reason);
            }

            foreach (var id in asked)
            {
                _agentVerdicts.Remove(id);
            }

            foreach (var (id, verdict) in parsed.Verdicts)
            {
                _agentVerdicts[id] = verdict;
            }

            _agentRunId = result.RunId;
            AgentStatus = $"The agent judged {parsed.Verdicts.Count} of {items.Count} item{(items.Count == 1 ? "" : "s")}.";
            Rebuild();
        }
        // Boundary: reading files and running the CLI. Shown on the card with Try again.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Verify run failed.");
            AgentError = ex.Message;
            AgentStatus = null;
        }
        finally
        {
            _askCancellation.Dispose();
            _askCancellation = null;
            IsAsking = false;
        }
    }

    private bool CanAskAgent() => IsAvailable && !IsAsking && Items.Any(i => i.Evidence != EvidenceKind.Tested);

    [RelayCommand(CanExecute = nameof(IsAsking))]
    private void CancelAsk() => _askCancellation?.Cancel();

    [RelayCommand(CanExecute = nameof(CanCloseNow))]
    private void Close() => CloseSpec(withExceptions: false);

    private bool CanCloseNow() => CanClose && !IsAsking;

    // R4.7: open items may stay open, each with a note, given in the Close dialog.
    [RelayCommand(CanExecute = nameof(CanCloseWithExceptions))]
    private async Task CloseWithExceptionsAsync()
    {
        if (_dialog is not null && !await _dialog.ShowAsync(this))
        {
            return;
        }

        CloseSpec(withExceptions: true);
    }

    private bool CanCloseWithExceptions() => IsAvailable && HasOpenItems && !IsAsking;

    // R4.6: a user's verdict wins over everything; null clears it.
    internal void SetUserVerdict(VerifyItemViewModel item, bool? met)
    {
        if (_workspace is not { } ws)
        {
            return;
        }

        var note = string.IsNullOrWhiteSpace(item.NoteDraft) ? null : item.NoteDraft.Trim();
        try
        {
            SpecCloseService.SetUserVerdict(ws.Spec, ws.Status, item.Id, met is { } value ? new UserVerdict(item.Id, value, note) : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CloseError = $"Couldn't save the verdict: {ex.Message}";
            return;
        }

        item.NoteDraft = string.Empty;
        Rebuild();
    }

    internal void OnExceptionNoteChanged() => UpdateCloseState();

    private void CloseSpec(bool withExceptions)
    {
        if (_workspace is not { } ws)
        {
            return;
        }

        var items = Items.Select(i => i.Item).ToList();
        var notes = ExceptionNotes();
        if (VerificationPlan.CloseBlockedReason(items, withExceptions, notes) is { } blocked)
        {
            CloseError = blocked;
            return;
        }

        var verdict = items.Any(i => i.IsOpen) ? SpecVerdict.DoneWithExceptions : SpecVerdict.Done;
        var record = new VerificationRecord(ws.Spec.Name, _time.GetUtcNow(), verdict, items, notes, CheckRun, _agentRunId);
        try
        {
            SpecCloseService.Close(ws.Spec, ws.Status, record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CloseError = $"Couldn't close the spec: {ex.Message}";
            return;
        }

        CloseError = null;

        // The gate picks up the new closure; Done ✓ shows in the rail and the spec list (T26).
        ws.Reload();
    }

    private Dictionary<string, string> ExceptionNotes() => Items
        .Where(i => i.IsOpen && !string.IsNullOrWhiteSpace(i.ExceptionNote))
        .ToDictionary(i => i.Id, i => i.ExceptionNote.Trim(), StringComparer.OrdinalIgnoreCase);

    private void Rebuild()
    {
        if (!ReferenceEquals(_workspace, _trace.Workspace))
        {
            // Another spec: the agent's verdicts were about the old one.
            _workspace = _trace.Workspace;
            _agentVerdicts.Clear();
            _agentRunId = null;
            AgentError = null;
            AgentStatus = null;
            CloseError = null;
        }

        var ws = _workspace;
        IsAvailable = ws is { Spec.FolderPath: not null, Kind: not SpecKind.SingleDocument, TasksDocument: not null };
        var progress = SpecProgressCalculator.Calculate(ws?.TasksDocument);
        OpenTaskCount = progress.Total - progress.Done;
        OpenTasksWarning = OpenTaskCount == 0 ? null : $"{OpenTaskCount} task{(OpenTaskCount == 1 ? "" : "s")} still open";
        CheckRunText = CheckRun is { } run
            ? $"Last check run: {run.PassedCount} of {run.Total} passed, {run.At.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}. {BasedOnChecksText}"
            : $"The checks haven't run yet. {BasedOnChecksText}";
        ClosedText = ws?.Gate.Closure switch
        {
            SpecClosure.Done => "This spec is closed: Done ✓",
            SpecClosure.DoneWithExceptions => "This spec is closed: Done with exceptions",
            SpecClosure.Reopened => "Reopened: requirements changed since verification",
            _ => null,
        };

        var drafts = Items.ToDictionary(i => i.Id, i => (i.NoteDraft, i.ExceptionNote), StringComparer.OrdinalIgnoreCase);
        Items.Clear();
        if (IsAvailable && ws is not null)
        {
            var user = ws.Status.Verification?.UserVerdictsById() ?? new Dictionary<string, UserVerdict>();
            var index = RequirementsIndexOf(ws)!;
            var plan = VerificationPlan.Build(index, _trace.Trace, _trace.Mentions, CheckRun, _agentVerdicts, user);
            foreach (var item in plan)
            {
                var row = new VerifyItemViewModel(item, user.ContainsKey(item.Id), this);
                if (drafts.TryGetValue(item.Id, out var draft))
                {
                    row.NoteDraft = draft.NoteDraft;
                    row.ExceptionNote = draft.ExceptionNote;
                }

                Items.Add(row);
            }
        }

        UpdateCloseState();
        AskAgentCommand.NotifyCanExecuteChanged();
    }

    private void UpdateCloseState()
    {
        var items = Items.Select(i => i.Item).ToList();
        HasOpenItems = items.Any(i => i.IsOpen);
        CloseBlockedReason = IsAvailable ? VerificationPlan.CloseBlockedReason(items, withExceptions: false) : "Open a spec folder to verify it.";
        ExceptionsBlockedReason = IsAvailable ? VerificationPlan.CloseBlockedReason(items, withExceptions: true, ExceptionNotes()) : CloseBlockedReason;
        OnPropertyChanged(nameof(CanClose));
        OnPropertyChanged(nameof(OpenItems));
        CloseCommand.NotifyCanExecuteChanged();
        CloseWithExceptionsCommand.NotifyCanExecuteChanged();
    }

    // R4.10: without IDs the plan falls back to one "Spec" item, so an empty index still works.
    private static RequirementIndex? RequirementsIndexOf(SpecWorkspaceViewModel ws) =>
        ws.RequirementsIndex ?? RequirementIndex.Parse(string.Empty);

    // Only files inside the project are read; missing or unreadable ones are left out.
    private static IReadOnlyList<VerifyFile> ReadFiles(string root, IReadOnlyList<VerifyFileRequest> requests)
    {
        var full = Path.GetFullPath(root);
        var prefix = full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
        var files = new List<VerifyFile>();
        foreach (var request in requests)
        {
            var path = Path.GetFullPath(Path.Combine(full, request.Path));
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !File.Exists(path))
            {
                continue;
            }

            try
            {
                files.Add(new VerifyFile(request.Path, File.ReadAllText(path), request.FocusLines));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left out; the prompt then has less to go on and the agent answers "unsure".
            }
        }

        return files;
    }
}

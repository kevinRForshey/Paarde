using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Review;

// specs/enforced-code-review T13, T16 (R2, R3.3, R5, R6). The review of the proposals in
// TutorialViewModel.Files: plans the rows under the effective policy, keeps each row's progress
// across edits (clearing it when what would be written changes), starts question generation in the
// background, and is the gate TutorialViewModel asks before applying.
public sealed partial class CodeReviewViewModel : ObservableObject, IReviewGateSource, IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(250);

    private readonly TutorialViewModel _tutorial;
    private readonly IReviewPolicyProvider _policy;
    private readonly IReviewQuestionService _questions;
    private readonly IPromptResultStore _results;
    private readonly IRunSessionStore _sessions;
    private readonly IUiDispatcher _dispatcher;
    private readonly Random _random;
    private readonly ILogger _logger;
    private readonly IUiTimer _replanTimer;
    private readonly Dictionary<(ReviewItemKind, string), ReviewItemViewModel> _rows = [];
    private readonly Dictionary<(string Path, string Hash, bool Whole), Task<QuestionPool>> _pools = [];
    private readonly HashSet<ProposedFileChangeViewModel> _watchedFiles = [];
    private IReadOnlyList<SpecDocumentRef> _specDocuments = [];
    private FileSystemWatcher? _specWatcher;
    private bool _replanPending;

    public CodeReviewViewModel(
        TutorialViewModel tutorial,
        IReviewPolicyProvider policy,
        IReviewQuestionService questions,
        IPromptResultStore results,
        IRunSessionStore sessions,
        IUiDispatcher dispatcher,
        Random? random = null,
        ILogger<CodeReviewViewModel>? logger = null)
    {
        _tutorial = tutorial;
        _policy = policy;
        _questions = questions;
        _results = results;
        _sessions = sessions;
        _dispatcher = dispatcher;
        _random = random ?? Random.Shared;
        _logger = logger ?? NullLogger<CodeReviewViewModel>.Instance;
        _replanTimer = dispatcher.CreateTimer(Debounce, () =>
        {
            _replanTimer!.Stop();
            Replan();
        });

        tutorial.Files.CollectionChanged += OnFilesChanged;
        tutorial.Applied += OnApplied;
        policy.PolicyChanged += (_, _) => Replan();
        foreach (var file in tutorial.Files)
        {
            Watch(file);
        }

        tutorial.PropertyChanged += OnTutorialPropertyChanged;
        tutorial.ReviewGate = this;
        Replan();
    }

    // Picking a row shows its diff; picking a file in the diff panel's list picks its row.
    partial void OnSelectedItemChanged(ReviewItemViewModel? value)
    {
        if (value?.File is { } file && !ReferenceEquals(_tutorial.SelectedFileListItem, file))
        {
            _tutorial.SelectedFileListItem = file;
        }
    }

    private void OnTutorialPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TutorialViewModel.SelectedFileListItem) && _tutorial.SelectedFileListItem is { } file
            && Items.FirstOrDefault(i => ReferenceEquals(i.File, file)) is { } row)
        {
            SelectedItem = row;
        }
    }

    public ObservableCollection<ReviewItemViewModel> Items { get; } = [];

    [ObservableProperty]
    private ReviewItemViewModel? _selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(BlockingReason), nameof(IsOpen))]
    private ReviewGateResult _gate = ReviewGateResult.Open;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LargeChangeNote))]
    private ReviewPlan _plan = ReviewPlan.None;

    public bool IsEnforced => _policy.Effective.IsEnforced;

    public ReviewMode Mode => _policy.Effective.Mode;

    public bool IsOpen => Gate.IsOpen;

    public string? BadgeText => _policy.BadgeText();

    public string? PolicyProblem => _policy.PolicyProblem();

    // "5 of 8 files reviewed" (R2.5).
    public string ProgressText
    {
        get
        {
            var files = Items.Where(i => !i.IsSpecCheck).ToList();
            var text = $"{files.Count(i => i.IsDone)} of {files.Count} file{(files.Count == 1 ? string.Empty : "s")} reviewed";
            var checks = Items.Count(i => i.IsSpecCheck);
            return checks == 0 ? text : $"{text} · {Items.Count(i => i.IsSpecCheck && i.IsDone)} of {checks} spec quiz{(checks == 1 ? string.Empty : "zes")} passed";
        }
    }

    // R5.4, R5.5: why the rows look the way they do on a large change.
    public string? LargeChangeNote => Plan switch
    {
        { LargeWithoutSpec: true } => "This is a large change with no spec behind it, so every file still needs review.",
        { IsLarge: true } when Mode == ReviewMode.SuperStrict => "Large change: pass a short quiz about each spec document. Ticking code files is optional.",
        { IsLarge: true } => "Large change: pass a short quiz about each spec document, and tick each file.",
        _ => null,
    };

    public string? BlockingReason
    {
        get
        {
            if (Gate.IsOpen)
            {
                return null;
            }

            var parts = new List<string>();
            if (Gate.FilesRemaining > 0)
            {
                parts.Add($"review {Gate.FilesRemaining} more file{(Gate.FilesRemaining == 1 ? string.Empty : "s")}");
            }

            if (Gate.SpecChecksRemaining > 0)
            {
                parts.Add($"pass {Gate.SpecChecksRemaining} spec quiz{(Gate.SpecChecksRemaining == 1 ? string.Empty : "zes")}");
            }

            var text = string.Join(" and ", parts);
            return char.ToUpperInvariant(text[0]) + text[1..] + " to apply.";
        }
    }

    public event EventHandler? GateChanged;

    // T16: the spec this change was built from (BuildStepViewModel, when it prepares the request).
    // Null for a change with no spec.
    public void SetActiveSpec(SpecFolder? spec)
    {
        var root = _results.WorkingDirectoryPath;
        var docs = new List<SpecDocumentRef>();
        if (spec is not null && !string.IsNullOrWhiteSpace(root))
        {
            foreach (var phase in new[] { SpecPhase.Requirements, SpecPhase.Design, SpecPhase.Tasks })
            {
                if (spec.PathFor(phase) is { Length: > 0 } path && File.Exists(path))
                {
                    docs.Add(new SpecDocumentRef(Path.GetRelativePath(root, path).Replace('\\', '/'), phase));
                }
            }
        }

        _specDocuments = docs;
        WatchSpec(spec is null || docs.Count == 0 ? null : Path.GetDirectoryName(spec.PathFor(docs[0].Phase)));
        Replan();
    }

    public bool CanApplyAll()
    {
        FlushPendingReplan();
        return !IsEnforced || Gate.IsOpen;
    }

    public bool CanApplyFile(string filePath)
    {
        FlushPendingReplan();
        return !IsEnforced || ReviewGate.CanApplyFile(filePath, Items.Select(i => (i.Plan, i.Progress)));
    }

    // R2.5: jump to the next row that isn't done, after the selected one.
    [RelayCommand]
    private void NextUnreviewed()
    {
        var start = SelectedItem is null ? -1 : Items.IndexOf(SelectedItem);
        for (var offset = 1; offset <= Items.Count; offset++)
        {
            var item = Items[(start + offset + Items.Count) % Items.Count];
            if (!item.IsDone)
            {
                SelectedItem = item;
                return;
            }
        }
    }

    public void Dispose()
    {
        _specWatcher?.Dispose();
        _replanTimer.Stop();
    }

    private void OnFilesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // A new run: nothing reviewed carries over.
            foreach (var file in _watchedFiles)
            {
                file.PropertyChanged -= OnFilePropertyChanged;
            }

            _watchedFiles.Clear();
            _rows.Clear();
        }

        foreach (var file in e.OldItems?.OfType<ProposedFileChangeViewModel>() ?? [])
        {
            file.PropertyChanged -= OnFilePropertyChanged;
            _watchedFiles.Remove(file);
        }

        foreach (var file in e.NewItems?.OfType<ProposedFileChangeViewModel>() ?? [])
        {
            Watch(file);
        }

        ScheduleReplan();
    }

    private void Watch(ProposedFileChangeViewModel file)
    {
        if (_watchedFiles.Add(file))
        {
            file.PropertyChanged += OnFilePropertyChanged;
        }
    }

    // R6.1: edits and hunk selection change what would be written.
    private void OnFilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProposedFileChangeViewModel.EditedContent) or nameof(ProposedFileChangeViewModel.IsSelected) or nameof(ProposedFileChangeViewModel.OriginalContent) or null or "")
        {
            ScheduleReplan();
        }
    }

    private void ScheduleReplan()
    {
        _replanPending = true;
        _replanTimer.Stop();
        _replanTimer.Start();
    }

    private void FlushPendingReplan()
    {
        if (_replanPending)
        {
            _replanTimer.Stop();
            Replan();
        }
    }

    private void Replan()
    {
        _replanPending = false;
        var policy = _policy.Effective;
        var inputs = _tutorial.Files.Select(f => (File: f, Input: new ReviewInput(f.FilePath, f.OriginalContent, f.BuildSelectedContent()))).ToList();
        var plan = ReviewGate.Plan(policy, inputs.Select(i => i.Input).ToList(), _specDocuments);
        Plan = plan;

        var keep = new List<ReviewItemViewModel>();
        var needQuestions = new List<ReviewItemViewModel>();
        foreach (var itemPlan in plan.Items)
        {
            var (file, input) = itemPlan.Kind == ReviewItemKind.SpecCheck
                ? (null, SpecInput(itemPlan.FilePath))
                : inputs.First(i => ReviewGate.SamePath(i.Input.FilePath, itemPlan.FilePath));
            var key = (itemPlan.Kind, itemPlan.FilePath);
            if (!_rows.TryGetValue(key, out var row) || (itemPlan.NeedsQuestion && row.Question is null))
            {
                // A stricter mode now asks a question first, so an earlier tick no longer counts;
                // the content hash carries over so Reconcile still sees edits.
                var carried = row?.Progress;
                row = CreateRow(itemPlan, input, file);
                if (carried is not null)
                {
                    row.Progress = carried with { Ticked = false };
                }

                _rows[key] = row;
            }
            else
            {
                row.Update(itemPlan, input);
            }

            var before = row.Progress;
            row.Progress = ReviewGate.Reconcile(before, input.ContentHash);
            var changed = before.ContentHash is not null && before.ContentHash != input.ContentHash;
            if (row.Question is not null && itemPlan.NeedsQuestion && (changed || (row.Question.PoolVersion == 0 && !row.Question.IsLoading)))
            {
                needQuestions.Add(row);
            }

            keep.Add(row);
        }

        foreach (var stale in _rows.Where(kv => !keep.Contains(kv.Value)).Select(kv => kv.Key).ToList())
        {
            _rows.Remove(stale);
        }

        SyncItems(keep);
        StartQuestions(needQuestions, plan);
        UpdateGate();
        OnPropertyChanged(nameof(IsEnforced));
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(PolicyProblem));
        OnPropertyChanged(nameof(LargeChangeNote));
    }

    private ReviewInput SpecInput(string relativePath)
    {
        var text = string.Empty;
        try
        {
            text = File.ReadAllText(Path.Combine(_results.WorkingDirectoryPath, relativePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't read spec document {Path} for the review.", relativePath);
        }

        return new ReviewInput(relativePath, text, text);
    }

    private ReviewItemViewModel CreateRow(ReviewItemPlan plan, ReviewInput input, ProposedFileChangeViewModel? file)
    {
        ReviewItemViewModel? row = null;
        if (plan.NeedsQuestion && plan.IsSpecDocument)
        {
            // specs/clean-flow-ui R4.12: a spec document gets the same quiz as the Spec step.
            row = new ReviewItemViewModel(plan, input, file, new ReviewQuizViewModel(refresh => LoadPoolAsync(row!, refresh), _random)
            {
                ShowsDocument = file is not null,
            });
        }
        else
        {
            var single = plan.NeedsQuestion
                ? new ReviewQuestionViewModel(refresh => LoadPoolAsync(row!, refresh), _random)
                : null;
            row = new ReviewItemViewModel(plan, input, file, single);
        }

        var question = row.Question;
        row.ProgressChanged += (_, _) => UpdateGate();
        if (question is not null && file is not null)
        {
            question.ShowLinesRequested += (_, q) => ShowLines(file, q);
        }

        return row;
    }

    // R3.6: "Show lines" focuses the file at the hunk holding the question's lines (the file's
    // top when the lines are outside any hunk).
    private void ShowLines(ProposedFileChangeViewModel file, ReviewQuestion question)
    {
        var hunk = file.DiffHunks.FirstOrDefault(h =>
            question.StartLine <= h.ProposedStartLine + Math.Max(h.ProposedLineCount, 1) - 1 && question.EndLine >= h.ProposedStartLine);
        _tutorial.RequestFileFocus(file, hunk);
    }

    private void SyncItems(List<ReviewItemViewModel> rows)
    {
        if (!Items.SequenceEqual(rows))
        {
            var selected = SelectedItem;
            Items.Clear();
            foreach (var row in rows)
            {
                Items.Add(row);
            }

            SelectedItem = selected is not null && rows.Contains(selected) ? selected : rows.FirstOrDefault();
        }
    }

    private ReviewQuestionRequest RequestFor(ReviewItemViewModel row)
    {
        var changeSet = Items.Where(i => !i.IsSpecCheck).Select(i => i.Input).ToList();
        return new ReviewQuestionRequest(row.Input, row.Plan.Phase, row.IsSpecCheck, changeSet);
    }

    // R3.3: one background batch for every row that needs a question, as soon as it's planned.
    private void StartQuestions(List<ReviewItemViewModel> rows, ReviewPlan plan)
    {
        var requests = rows.Select(RequestFor).Where(r => !_pools.ContainsKey(PoolKey(r))).ToList();
        if (requests.Count > 0)
        {
            var batch = GenerateSafelyAsync(requests, refresh: false);
            foreach (var request in requests)
            {
                _pools[PoolKey(request)] = PoolFromAsync(batch, request);
            }
        }

        foreach (var row in rows)
        {
            _ = row.ResetQuestionsAsync();
        }
    }

    private Task<QuestionPool> LoadPoolAsync(ReviewItemViewModel row, bool refresh)
    {
        var request = RequestFor(row);
        var key = PoolKey(request);
        if (refresh || !_pools.TryGetValue(key, out var pool))
        {
            pool = PoolFromAsync(GenerateSafelyAsync([request], refresh), request);
            _pools[key] = pool;
        }

        return pool;
    }

    private static (string, string, bool) PoolKey(ReviewQuestionRequest r) => (r.Input.FilePath, r.Input.ContentHash, r.WholeDocument);

    private static async Task<QuestionPool> PoolFromAsync(Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> batch, ReviewQuestionRequest request)
    {
        var pools = await batch;
        return pools.TryGetValue(request, out var pool) ? pool : new QuestionPool([], false, "No questions came back for this file.");
    }

    private async Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> GenerateSafelyAsync(IReadOnlyList<ReviewQuestionRequest> requests, bool refresh)
    {
        try
        {
            return await _questions.GenerateAsync(requests, _results.WorkingDirectoryPath, refresh);
        }
        // Boundary: background generation with no caller to report to. The rows show as blocked
        // with Try again instead (R3.10).
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Generating review questions failed.");
            return requests.ToDictionary(r => r, _ => new QuestionPool([], false, $"Generating questions failed: {ex.Message}"));
        }
    }

    private void UpdateGate()
    {
        var result = IsEnforced ? ReviewGate.Evaluate(Items.Select(i => (i.Plan, i.Progress))) : ReviewGateResult.Open;
        Gate = result;
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(BlockingReason));
        GateChanged?.Invoke(this, EventArgs.Empty);
    }

    // R7.1: what the review looked like when the change went in.
    public ReviewRecord ToRecord() => new(
        Mode,
        _policy.ModeFromRepo(),
        Plan.IsLarge,
        Items.Select(i => i.ToRecord()).ToList(),
        _questions.RunCount);

    // R7.3: the review behind changes applied since the last commit, for the commit trailer.
    public ReviewRecord? UncommittedRecord { get; private set; }

    // "Paarde-Review: …" when the trailer is on (locally or by the project) and there's a review
    // to report. Null otherwise.
    public string? PendingCommitTrailer => _policy.Effective.CommitTrailer && UncommittedRecord is { } record ? record.CommitTrailer() : null;

    public void MarkCommitted() => UncommittedRecord = null;

    private void OnApplied(object? sender, EventArgs e)
    {
        if (IsEnforced && Items.Count > 0)
        {
            var record = ToRecord();
            UncommittedRecord = record;
            _sessions.AttachReview(record);
        }
    }

    // R6.3: a spec check is about the document as it is now; re-plan when it changes on disk.
    private void WatchSpec(string? folder)
    {
        _specWatcher?.Dispose();
        _specWatcher = null;
        if (folder is null || !Directory.Exists(folder))
        {
            return;
        }

        try
        {
            _specWatcher = new FileSystemWatcher(folder, "*.md") { EnableRaisingEvents = true };
            FileSystemEventHandler onChange = (_, _) => _dispatcher.Post(ScheduleReplan);
            _specWatcher.Changed += onChange;
            _specWatcher.Created += onChange;
            _specWatcher.Deleted += onChange;
            _specWatcher.Renamed += (s, e) => onChange(s, e);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Couldn't watch {Folder} for spec changes.", folder);
        }
    }
}

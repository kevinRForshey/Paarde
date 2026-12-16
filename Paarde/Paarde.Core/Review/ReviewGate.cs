using System.Text.RegularExpressions;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.Specs;

namespace Paarde.Core.Review;

// One proposed file as the review sees it: what it was and what applying it now would write (the
// selected hunks only, specs/enforced-code-review R5.6). Paths are relative to the project.
public sealed class ReviewInput(string filePath, string originalContent, string selectedContent)
{
    private IReadOnlyList<DiffLine>? _diff;

    public string FilePath { get; } = filePath;

    public string OriginalContent { get; } = originalContent;

    public string SelectedContent { get; } = selectedContent;

    public IReadOnlyList<DiffLine> Diff => _diff ??= DiffBuilder.BuildLineDiff(OriginalContent, SelectedContent);

    public int AddedLines => Diff.Count(l => l.Kind == DiffLineKind.Added);

    public int RemovedLines => Diff.Count(l => l.Kind == DiffLineKind.Removed);

    public bool HasChange => AddedLines + RemovedLines > 0;

    public string ContentHash => SpecContentHash.Compute(SelectedContent);
}

// R1.2: a change set is large when it has more files, or more changed lines, than the thresholds.
public sealed record ChangeSetSize(int Files, int ChangedLines)
{
    public static ChangeSetSize Measure(IEnumerable<ReviewInput> files)
    {
        var changed = files.Where(f => f.HasChange).ToList();
        return new ChangeSetSize(changed.Count, changed.Sum(f => f.AddedLines + f.RemovedLines));
    }

    public bool IsLarge(ReviewPolicy policy) =>
        Files > policy.LargeFileThreshold || ChangedLines > policy.LargeLineThreshold;
}

public enum ReviewItemKind
{
    CodeFile,
    SpecFileInChange,
    SpecCheck,
}

// A spec document the review knows about: its path (relative to the project) and which phase it
// is. A single-document task list counts as Tasks.
public sealed record SpecDocumentRef(string FilePath, SpecPhase Phase);

// What one row of the review needs before it counts as done (R5).
public sealed record ReviewItemPlan(
    ReviewItemKind Kind,
    string FilePath,
    bool NeedsCheckbox,
    bool NeedsQuestion,
    bool Optional,
    SpecPhase? Phase = null)
{
    public bool IsSpecDocument => Phase is not null;
}

public sealed record ReviewPlan(
    IReadOnlyList<ReviewItemPlan> Items,
    ChangeSetSize Size,
    bool IsLarge,
    bool LargeWithoutSpec)
{
    public static ReviewPlan None { get; } = new([], new ChangeSetSize(0, 0), false, false);
}

// The progress a row has made, compared against its plan to decide whether it's done.
public sealed record ReviewItemProgress(bool Ticked, bool QuestionPassed, string? ContentHash, bool ChangedSinceReview = false)
{
    public static ReviewItemProgress None { get; } = new(false, false, null);
}

public sealed record ReviewGateResult(bool IsOpen, int FilesRemaining, int SpecChecksRemaining)
{
    public static ReviewGateResult Open { get; } = new(true, 0, 0);
}

public static partial class ReviewGate
{
    // R4.1: specs/<name>/{requirements,design,tasks}.md and the same under .kiro/specs.
    public static SpecPhase? SpecPhaseOf(string relativePath)
    {
        var match = SpecDocumentPattern().Match(relativePath.Replace('\\', '/'));
        if (!match.Success)
        {
            return null;
        }

        return match.Groups["phase"].Value.ToLowerInvariant() switch
        {
            "requirements" => SpecPhase.Requirements,
            "design" => SpecPhase.Design,
            _ => SpecPhase.Tasks,
        };
    }

    // R5: which rows the review has and what each one needs. activeSpecDocuments are the documents
    // of the spec this change was built from (empty when there's none). A file only counts when
    // applying it would change something (R2.7).
    public static ReviewPlan Plan(ReviewPolicy policy, IReadOnlyList<ReviewInput> files, IReadOnlyList<SpecDocumentRef> activeSpecDocuments)
    {
        if (!policy.IsEnforced)
        {
            return ReviewPlan.None;
        }

        var changed = files.Where(f => f.HasChange).ToList();
        var size = ChangeSetSize.Measure(changed);
        var isLarge = size.IsLarge(policy);
        var hasSpec = activeSpecDocuments.Count > 0;
        var exempt = isLarge && hasSpec;
        var superStrict = policy.Mode == ReviewMode.SuperStrict;
        var items = new List<ReviewItemPlan>();

        if (exempt)
        {
            // R5.4: one question per document of the spec being built, unless that document is in
            // the change itself (R4.4 covers it there).
            foreach (var doc in activeSpecDocuments)
            {
                if (!changed.Any(f => SamePath(f.FilePath, doc.FilePath)))
                {
                    items.Add(new ReviewItemPlan(ReviewItemKind.SpecCheck, doc.FilePath, NeedsCheckbox: false, NeedsQuestion: true, Optional: false, doc.Phase));
                }
            }
        }

        foreach (var file in changed.OrderBy(f => f.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            var phase = SpecPhaseOf(file.FilePath)
                ?? activeSpecDocuments.FirstOrDefault(d => SamePath(d.FilePath, file.FilePath))?.Phase;
            if (phase is not null)
            {
                // R4.4: a spec document in the change always needs both, at any size.
                items.Add(new ReviewItemPlan(ReviewItemKind.SpecFileInChange, file.FilePath, true, true, false, phase));
            }
            else if (exempt && superStrict)
            {
                // R5.4: Super strict trades per-file questions for the spec checks.
                items.Add(new ReviewItemPlan(ReviewItemKind.CodeFile, file.FilePath, true, false, Optional: true));
            }
            else
            {
                items.Add(new ReviewItemPlan(ReviewItemKind.CodeFile, file.FilePath, true, superStrict, false));
            }
        }

        // Spec checks first, then spec documents in the change, then code (design: item order).
        var ordered = items
            .OrderBy(i => i.Kind switch { ReviewItemKind.SpecCheck => 0, ReviewItemKind.SpecFileInChange => 1, _ => 2 })
            .ToList();
        return new ReviewPlan(ordered, size, isLarge, LargeWithoutSpec: isLarge && !hasSpec);
    }

    public static bool IsDone(ReviewItemPlan plan, ReviewItemProgress progress) =>
        plan.Optional
        || ((!plan.NeedsCheckbox || progress.Ticked) && (!plan.NeedsQuestion || progress.QuestionPassed));

    // The checkbox may be ticked once any question the row needs has been answered.
    public static bool CanTick(ReviewItemPlan plan, ReviewItemProgress progress) =>
        plan.NeedsCheckbox && (!plan.NeedsQuestion || progress.QuestionPassed);

    // R5, R2.6: Apply is allowed only when every row is done.
    public static ReviewGateResult Evaluate(IEnumerable<(ReviewItemPlan Plan, ReviewItemProgress Progress)> items)
    {
        var files = 0;
        var checks = 0;
        foreach (var (plan, progress) in items)
        {
            if (IsDone(plan, progress))
            {
                continue;
            }

            if (plan.Kind == ReviewItemKind.SpecCheck)
            {
                checks++;
            }
            else
            {
                files++;
            }
        }

        return new ReviewGateResult(files == 0 && checks == 0, files, checks);
    }

    // R5.7: one file may be applied on its own once it's done, but large-change spec checks still
    // stand in front of every file.
    public static bool CanApplyFile(string filePath, IEnumerable<(ReviewItemPlan Plan, ReviewItemProgress Progress)> items)
    {
        foreach (var (plan, progress) in items)
        {
            var relevant = plan.Kind == ReviewItemKind.SpecCheck || SamePath(plan.FilePath, filePath);
            if (relevant && !IsDone(plan, progress))
            {
                return false;
            }
        }

        return true;
    }

    // R6.1: a row is reviewed against a hash of what it would write. When that changes, the tick
    // clears, and so does a passed question (it was about content that's gone).
    public static ReviewItemProgress Reconcile(ReviewItemProgress progress, string currentHash)
    {
        if (progress.ContentHash is null || progress.ContentHash == currentHash)
        {
            return progress with { ContentHash = currentHash };
        }

        var hadProgress = progress.Ticked || progress.QuestionPassed;
        return new ReviewItemProgress(false, false, currentHash, ChangedSinceReview: hadProgress || progress.ChangedSinceReview);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string Normalize(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized.TrimStart('/');
    }

    [GeneratedRegex(@"(?:^|/)(?:\.kiro/)?specs/[^/]+/(?<phase>requirements|design|tasks)\.md$", RegexOptions.IgnoreCase)]
    private static partial Regex SpecDocumentPattern();
}

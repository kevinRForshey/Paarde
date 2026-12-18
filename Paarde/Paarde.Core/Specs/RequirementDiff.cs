using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// specs/spec-closed-loop R3.1: a hash of each requirement's text, recorded when requirements.md is
// approved, so a later edit can say which requirements changed rather than only "the file changed".
public static class RequirementHashes
{
    public static Dictionary<string, string> Compute(RequirementIndex index) =>
        index.Ids.ToDictionary(id => id, id => SpecContentHash.Compute(index.FullTextOf(id)), StringComparer.OrdinalIgnoreCase);

    // Stored beside the hashes so the Impact dialog can show what a requirement used to say.
    public static Dictionary<string, string> Texts(RequirementIndex index) =>
        index.Ids.ToDictionary(id => id, index.FullTextOf, StringComparer.OrdinalIgnoreCase);
}

public enum RequirementChangeKind
{
    Changed,
    Added,
    Removed,
}

// OldText is null for an added requirement, or when the old text wasn't recorded; NewText is null for
// a removed one.
public sealed record RequirementChange(string Id, RequirementChangeKind Kind, string? OldText, string? NewText);

// A done task that refers to a changed or removed requirement (or one above or below it), and which.
public sealed record AffectedTask(SpecItem Task, IReadOnlyList<string> ChangedIds);

public static class RequirementDiff
{
    // R3.2: changed (hash differs), added (no recorded hash) and removed (recorded, no longer
    // defined). Current requirements come in document order, then removed ones in recorded order.
    public static IReadOnlyList<RequirementChange> Compare(
        IReadOnlyDictionary<string, string> recordedHashes,
        IReadOnlyDictionary<string, string>? recordedTexts,
        RequirementIndex current)
    {
        var recorded = new Dictionary<string, string>(recordedHashes, StringComparer.OrdinalIgnoreCase);
        var texts = recordedTexts is null
            ? null
            : new Dictionary<string, string>(recordedTexts, StringComparer.OrdinalIgnoreCase);
        string? OldText(string id) => texts is not null && texts.TryGetValue(id, out var text) ? text : null;

        var changes = new List<RequirementChange>();
        foreach (var id in current.Ids)
        {
            var newText = current.FullTextOf(id);
            if (!recorded.TryGetValue(id, out var hash))
            {
                changes.Add(new RequirementChange(id, RequirementChangeKind.Added, null, newText));
            }
            else if (!string.Equals(hash, SpecContentHash.Compute(newText), StringComparison.OrdinalIgnoreCase))
            {
                changes.Add(new RequirementChange(id, RequirementChangeKind.Changed, OldText(id), newText));
            }
        }

        foreach (var id in recordedHashes.Keys.Where(id => !current.IsDefined(id)))
        {
            changes.Add(new RequirementChange(id, RequirementChangeKind.Removed, OldText(id), null));
        }

        return changes;
    }

    // R3.3: done tasks that refer to a changed or removed requirement, its parent or its child. An
    // added requirement affects nothing already built.
    public static IReadOnlyList<AffectedTask> AffectedTasks(IReadOnlyList<RequirementChange> changes, TraceabilityReport report)
    {
        var touched = changes.Where(c => c.Kind != RequirementChangeKind.Added).Select(c => c.Id).ToList();
        if (touched.Count == 0)
        {
            return [];
        }

        var affected = new List<AffectedTask>();
        foreach (var (task, references) in report.TaskReferences)
        {
            if (task.Checked != true)
            {
                continue;
            }

            var ids = touched.Where(id => references.Any(r => Related(r, id))).ToList();
            if (ids.Count > 0)
            {
                affected.Add(new AffectedTask(task, ids));
            }
        }

        return affected.OrderBy(a => a.Task.SourceLine).ToList();
    }

    // R3.7: the dated note a reopened task gets, in the style of the Done notes:
    // "_2026-12-17: Reopened — R2.3 changed._", or "R1.1 and R1.2 changed; R2.1 removed".
    public static string ReopenedNote(DateOnly date, IEnumerable<RequirementChange> changes)
    {
        var list = changes.ToList();
        var parts = new List<string>();
        foreach (var (kind, verb) in new[] { (RequirementChangeKind.Changed, "changed"), (RequirementChangeKind.Removed, "removed") })
        {
            var ids = list.Where(c => c.Kind == kind).Select(c => c.Id).ToList();
            if (ids.Count > 0)
            {
                parts.Add($"{JoinAnd(ids)} {verb}");
            }
        }

        var reason = parts.Count == 0 ? "requirements changed" : string.Join("; ", parts);
        return $"_{date:yyyy-MM-dd}: Reopened — {reason}._";
    }

    private static string JoinAnd(IReadOnlyList<string> ids) =>
        ids.Count == 1 ? ids[0] : string.Join(", ", ids.Take(ids.Count - 1)) + " and " + ids[^1];

    private static bool Related(string a, string b) =>
        RequirementIndex.SelfAndAncestors(a).Contains(b, StringComparer.OrdinalIgnoreCase) ||
        RequirementIndex.SelfAndAncestors(b).Contains(a, StringComparer.OrdinalIgnoreCase);
}

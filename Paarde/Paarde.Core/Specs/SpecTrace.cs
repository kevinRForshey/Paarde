using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// specs/spec-closed-loop R2.8: the Trace view's filters.
public enum TraceFilter
{
    All,
    NoTasks,
    NoTests,
    Changed,
}

public sealed record TracedTask(string Id, string Title, bool IsDone);

// One file the covering tasks' applies wrote, summed over those applies (R2.1).
public sealed record TracedFileChange(string Path, int Added, int Removed, IReadOnlyList<string> TaskIds, DateTimeOffset LastAt);

// specs/spec-closed-loop R2.5, R2.7: one leaf requirement's trace.
public sealed record RequirementTraceRow(
    string Id,
    string Text,
    IReadOnlyList<TracedTask> Tasks,
    IReadOnlyList<TracedFileChange> Files,
    IReadOnlyList<IdMention> Mentions,
    bool IsChanged)
{
    public int DoneCount => Tasks.Count(t => t.IsDone);

    public IReadOnlyList<IdMention> CodeMentions => [.. Mentions.Where(m => !m.IsTest)];

    public IReadOnlyList<IdMention> TestMentions => [.. Mentions.Where(m => m.IsTest)];

    public bool HasTests => Mentions.Any(m => m.IsTest);

    public bool Matches(TraceFilter filter) => filter switch
    {
        TraceFilter.NoTasks => Tasks.Count == 0,
        TraceFilter.NoTests => !HasTests,
        TraceFilter.Changed => IsChanged,
        _ => true,
    };
}

// specs/spec-closed-loop R2.5: joins the requirements, the tasks that cover them, trace.json's
// entries and the project's mentions into one row per leaf requirement. Pure; TraceViewModel rebuilds
// it when any input changes.
public sealed class SpecTrace
{
    private SpecTrace(IReadOnlyList<RequirementTraceRow> rows) => Rows = rows;

    public static SpecTrace Empty { get; } = new([]);

    // One per leaf requirement, in document order (R2.7).
    public IReadOnlyList<RequirementTraceRow> Rows { get; }

    public IReadOnlyList<RequirementTraceRow> Filter(TraceFilter filter) => [.. Rows.Where(r => r.Matches(filter))];

    public int CountOf(TraceFilter filter) => Rows.Count(r => r.Matches(filter));

    // `changed` holds the IDs R3 found changed since the last approval (none when nothing is recorded).
    // A row's mentions are those of the requirement, its ancestors and descendants, and the IDs of the
    // tasks that cover it, so a "// T7" comment traces to T7's requirements.
    public static SpecTrace Build(
        RequirementIndex index,
        TraceabilityReport report,
        TaskIdAssigner tasks,
        IReadOnlyList<TraceEntry> entries,
        IReadOnlyList<IdMention> mentions,
        IReadOnlySet<string>? changed = null)
    {
        var taskIds = new Dictionary<SpecItem, string>(ReferenceEqualityComparer.Instance);
        foreach (var task in tasks.All)
        {
            taskIds[task.Item] = task.Id;
        }

        var entriesByTask = entries.ToLookup(e => e.TaskId, StringComparer.OrdinalIgnoreCase);
        var mentionsById = mentions.ToLookup(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var mentionedIds = mentionsById.Select(g => g.Key).ToList();

        var rows = new List<RequirementTraceRow>(index.Leaves.Count);
        foreach (var leaf in index.Leaves)
        {
            var covering = report.TaskReferences
                .Where(pair => taskIds.ContainsKey(pair.Key) && pair.Value.Any(r => RequirementIndex.AreRelated(r, leaf)))
                .Select(pair => pair.Key)
                .OrderBy(item => item.SourceLine)
                .Select(item => new TracedTask(taskIds[item], SpecBuildContext.DisplayTitle(item.Title), item.Checked == true))
                .ToList();

            var files = covering
                .SelectMany(t => entriesByTask[t.Id])
                .GroupBy(e => e.Path, StringComparer.Ordinal)
                .Select(g => new TracedFileChange(
                    g.Key,
                    g.Sum(e => e.Added),
                    g.Sum(e => e.Removed),
                    [.. g.Select(e => e.TaskId).Distinct(StringComparer.OrdinalIgnoreCase).Order(SpecIdOrder.Comparer)],
                    g.Max(e => e.At)))
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ToList();

            var traced = mentionedIds
                .Where(id => RequirementIndex.AreRelated(id, leaf) ||
                             covering.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                .SelectMany(id => mentionsById[id])
                .OrderBy(m => m.Path, StringComparer.Ordinal)
                .ThenBy(m => m.Line)
                .ThenBy(m => m.Id, SpecIdOrder.Comparer)
                .ToList();

            var isChanged = changed is not null && changed.Any(id => RequirementIndex.AreRelated(id, leaf));
            rows.Add(new RequirementTraceRow(leaf, index.TextOf(leaf), covering, files, traced, isChanged));
        }

        return new SpecTrace(rows);
    }
}

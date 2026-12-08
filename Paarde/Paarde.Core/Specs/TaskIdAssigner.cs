using System.Text.RegularExpressions;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

public sealed record TaskId(string Id, SpecItem Item);

// specs/sdd-workflow R6.1: gives every leaf task a short ID the Build prompt and the agent's
// completedTasks report can share. A task's own leading ID (T3, T10a, W1, 3.2) wins; otherwise it
// is #<1-based position among all leaf tasks>, which is stable for a given document.
public sealed partial class TaskIdAssigner
{
    private readonly Dictionary<string, SpecItem> _byId;

    private TaskIdAssigner(IReadOnlyList<TaskId> all)
    {
        All = all;
        Open = all.Where(t => t.Item.Checked != true).ToList();
        _byId = all.ToDictionary(t => t.Id, t => t.Item, StringComparer.OrdinalIgnoreCase);
    }

    // Every leaf task, open or done, in document order.
    public IReadOnlyList<TaskId> All { get; }

    public IReadOnlyList<TaskId> Open { get; }

    public static TaskIdAssigner Assign(SpecDocument document)
    {
        var leaves = LeafTasks(document);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new List<TaskId>(leaves.Count);
        for (var i = 0; i < leaves.Count; i++)
        {
            var leading = LeadingId(leaves[i].Title);
            var id = leading is not null && used.Add(leading) ? leading : $"#{i + 1}";
            used.Add(id);
            ids.Add(new TaskId(id, leaves[i]));
        }

        return new TaskIdAssigner(ids);
    }

    // The items that are built: task-list items with no task-list items below them. This is the
    // same rule the Spec step's checklist uses (SpecTodoViewModel.GetOpenItemTitles).
    public static IReadOnlyList<SpecItem> LeafTasks(SpecDocument document) =>
        document.AllItems()
            .Where(i => i.HasOwnCheckbox && i.CheckableItems().Count() == 1)
            .ToList();

    // Looks a task up by the ID the agent reported. Tolerates "**T3**", " t3 " and a bare "4" for "#4".
    public SpecItem? Find(string id)
    {
        var key = id.Trim().Trim('*', '`', '"', '\'').Trim();
        if (key.Length == 0)
        {
            return null;
        }

        if (_byId.TryGetValue(key, out var item))
        {
            return item;
        }

        return key.All(char.IsAsciiDigit) && _byId.TryGetValue("#" + key, out item) ? item : null;
    }

    public string? IdOf(SpecItem item) => All.FirstOrDefault(t => ReferenceEquals(t.Item, item))?.Id;

    internal static string? LeadingId(string title)
    {
        var match = LeadingIdPattern().Match(title);
        return match.Success ? match.Groups["id"].Value : null;
    }

    [GeneratedRegex(@"^\s*(?:\*\*)?(?<id>[A-Z]\d+[a-z]?(?:\.\d+)*|\d+(?:\.\d+)+)(?:\*\*)?(?=[\s:.)\-–—]|$)")]
    private static partial Regex LeadingIdPattern();
}

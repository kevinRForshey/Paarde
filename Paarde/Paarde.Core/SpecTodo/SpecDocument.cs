namespace Paarde.Core.SpecTodo;

// specs/spec-todo (SF-2, SF-3, SF-7): the type of a spec item. A C# port of the SpecToToDoList
// Rider plugin's ItemKind; keep the two in step.
public enum SpecItemKind
{
    Epic,
    Feature,
    Story,
    Task,
    Subtask,
    Bug,
    Chore,
    Milestone,
    Section,
}

public static class SpecItemKindInfo
{
    public static string DisplayName(this SpecItemKind kind) => kind.ToString();

    public static string PluralName(this SpecItemKind kind) => kind switch
    {
        SpecItemKind.Story => "Stories",
        _ => kind + "s",
    };

    // The prefix written in Markdown ("Epic" in "## Epic: Billing"); null for Section, which has none.
    public static string? Prefix(this SpecItemKind kind) => kind == SpecItemKind.Section ? null : kind.ToString();

    public static SpecItemKind? FromPrefix(string word) => word.ToLowerInvariant() switch
    {
        "epic" => SpecItemKind.Epic,
        "feature" => SpecItemKind.Feature,
        "story" => SpecItemKind.Story,
        "task" => SpecItemKind.Task,
        "subtask" or "sub-task" => SpecItemKind.Subtask,
        "bug" => SpecItemKind.Bug,
        "chore" => SpecItemKind.Chore,
        "milestone" => SpecItemKind.Milestone,
        _ => null,
    };
}

// How an item is written in Markdown.
public abstract record SpecItemStyle;

// ATX heading. HasCheckbox = SF-4 `## [x] Title`. Leading is the 0-3 spaces before the '#'s.
public sealed record HeadingStyle(int Level, string Leading = "", bool HasCheckbox = false) : SpecItemStyle;

// GFM task-list line. Indent is the leading whitespace, Marker is `-`, `*`, `+`, `1.` ...
// HasBox is false for a plain list item (SF-13): it counts as open, and its `[x]` is written only
// while it is checked, so unchecking it restores the original line.
public sealed record CheckboxStyle(string Indent, string Marker, bool HasBox = true) : SpecItemStyle;

public enum SpecItemStatus
{
    Done,
    Open,
    Partial,
    None,
}

// A node in the document tree. Pre-order traversal of all nodes yields the document lines in order.
public abstract class SpecNode
{
    public SpecItem? Parent { get; internal set; }
}

// An opaque line preserved byte-for-byte (SF-10). For CRLF documents it still ends with '\r'.
public sealed class TextLine(string text) : SpecNode
{
    public string Text { get; } = text;

    public override string ToString() => $"TextLine({Text})";
}

// A recognised item: heading or task-list line. OriginalLine is the exact source text; it is
// re-emitted verbatim unless Modified is set (R6.2).
public sealed class SpecItem : SpecNode
{
    public SpecItem(
        SpecItemStyle style,
        SpecItemKind kind,
        string title,
        bool? isChecked,
        string prefixRaw = "",
        bool? explicitKind = null,
        string? originalLine = null,
        int sourceLine = -1)
    {
        Style = style;
        Kind = kind;
        Title = title;
        Checked = isChecked;
        PrefixRaw = prefixRaw;
        ExplicitKind = explicitKind ?? prefixRaw.Length > 0;
        OriginalLine = originalLine;
        SourceLine = sourceLine;
        Modified = originalLine is null;
    }

    public SpecItemStyle Style { get; internal set; }

    public SpecItemKind Kind { get; internal set; }

    public string Title { get; internal set; }

    // Own checkbox state; null when the item has no checkbox (plain heading).
    public bool? Checked { get; internal set; }

    // Character used inside the brackets when checked ('x' or 'X'), preserved for round-trips.
    public char CheckedChar { get; internal set; } = 'x';

    // Kind prefix exactly as written, e.g. "Task: " or "**Bug** - "; empty if none.
    public string PrefixRaw { get; internal set; }

    // Whether the kind was written explicitly (prefix present) rather than inferred.
    public bool ExplicitKind { get; internal set; }

    public string? OriginalLine { get; }

    // 0-based line number in the text the model was parsed from; -1 for items added since.
    public int SourceLine { get; }

    // True when the line must be regenerated on serialisation.
    public bool Modified { get; internal set; }

    public List<SpecNode> Children { get; } = new();

    public bool IsHeading => Style is HeadingStyle;

    public bool IsCheckbox => Style is CheckboxStyle;

    public bool HasOwnCheckbox => Checked is not null;

    public IEnumerable<SpecItem> ChildItems => Children.OfType<SpecItem>();

    public IEnumerable<SpecItem> Descendants()
    {
        foreach (var child in ChildItems)
        {
            yield return child;
            foreach (var d in child.Descendants())
            {
                yield return d;
            }
        }
    }

    // All items that carry a checkbox: this one (if any) plus descendants.
    public IEnumerable<SpecItem> CheckableItems()
    {
        if (HasOwnCheckbox)
        {
            yield return this;
        }

        foreach (var d in Descendants())
        {
            if (d.HasOwnCheckbox)
            {
                yield return d;
            }
        }
    }

    // Effective status: own checkbox if there are no checkable descendants, otherwise derived.
    public SpecItemStatus Status
    {
        get
        {
            var all = CheckableItems().ToList();
            if (all.Count == (HasOwnCheckbox ? 1 : 0))
            {
                return Checked switch
                {
                    true => SpecItemStatus.Done,
                    false => SpecItemStatus.Open,
                    null => SpecItemStatus.None,
                };
            }

            var done = all.Count(i => i.Checked == true);
            return done == 0 ? SpecItemStatus.Open : done == all.Count ? SpecItemStatus.Done : SpecItemStatus.Partial;
        }
    }

    // Ancestors from the top-level item down to (excluding) this item; the synthetic root is left out.
    public IReadOnlyList<SpecItem> Path()
    {
        var path = new List<SpecItem>();
        for (var p = Parent; p?.Parent is not null; p = p.Parent)
        {
            path.Add(p);
        }

        path.Reverse();
        return path;
    }

    // Stable identity for expansion state and selection restore (R3.8): the chain of Kind:Title
    // segments, each with its index among same-kind, same-titled siblings. Changes on rename.
    public string Key
    {
        get
        {
            var segments = new List<string>();
            for (var item = this; item.Parent is not null; item = item.Parent)
            {
                var occurrence = 0;
                foreach (var sibling in item.Parent.ChildItems)
                {
                    if (ReferenceEquals(sibling, item))
                    {
                        break;
                    }

                    if (sibling.Kind == item.Kind && sibling.Title == item.Title)
                    {
                        occurrence++;
                    }
                }

                segments.Add($"{item.Kind}:{item.Title}#{occurrence}");
            }

            segments.Reverse();
            return string.Join("/", segments);
        }
    }

    internal void AddChild(SpecNode node) => AddChild(node, Children.Count);

    internal void AddChild(SpecNode node, int index)
    {
        node.Parent = this;
        Children.Insert(index, node);
    }

    public override string ToString() => $"SpecItem({Kind} '{Title}' checked={Checked})";
}

// A parsed spec. Root is a synthetic level-0 heading whose children are the top-level nodes.
public sealed class SpecDocument(SpecItem root, string lineSeparator, bool trailingNewline)
{
    public SpecItem Root { get; } = root;

    public string LineSeparator { get; } = lineSeparator;

    public bool TrailingNewline { get; } = trailingNewline;

    // Set when items were added, removed or moved.
    public bool StructureModified { get; internal set; }

    public bool IsModified => StructureModified || AllItems().Any(i => i.Modified);

    public IEnumerable<SpecItem> AllItems() => Root.Descendants();

    // Kept for existing callers; the counting rule lives in SpecProgressCalculator.
    public (int Done, int Total) Progress()
    {
        var progress = SpecProgressCalculator.Calculate(this);
        return (progress.Done, progress.Total);
    }

    internal static SpecItem NewRoot() =>
        new(new HeadingStyle(0), SpecItemKind.Section, string.Empty, null, originalLine: string.Empty);
}

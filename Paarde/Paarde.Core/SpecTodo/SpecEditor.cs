using System.Text.RegularExpressions;

namespace Paarde.Core.SpecTodo;

// Mutation operations on a SpecDocument (specs/spec-todo R4, R5). A C# port of the SpecToToDoList
// Rider plugin's SpecEditor; keep the two in step.
//
// Every operation keeps the tree consistent with what SpecParser would produce from the serialised
// text, so saving and re-parsing yields the same structure the user sees (AC-4).
public sealed class SpecEditor(SpecDocument doc)
{
    private static readonly Regex LineBreaks = new("[\r\n]+", RegexOptions.CultureInvariant);

    public SpecDocument Document { get; } = doc;

    private TextLine Blank() => new(Document.LineSeparator == "\r\n" ? "\r" : string.Empty);

    // ---------------------------------------------------------------- checking (R4)

    // Sets item's own checkbox (if any) and every checkable descendant to done. Returns true if anything changed.
    public bool SetChecked(SpecItem item, bool done)
    {
        if (item.Style is HeadingStyle heading && !item.CheckableItems().Any())
        {
            // R4.4: a plain heading with nothing checkable beneath it gets its own checkbox.
            item.Style = heading with { HasCheckbox = true };
            item.Checked = done;
            item.Modified = true;
            return true;
        }

        var changed = false;
        foreach (var it in item.CheckableItems().ToList())
        {
            if (it.Checked != done)
            {
                it.Checked = done;
                if (done && it.CheckedChar == ' ')
                {
                    it.CheckedChar = 'x';
                }

                it.Modified = true;
                changed = true;
            }
        }

        return changed;
    }

    // ---------------------------------------------------------------- editing (R5)

    public bool Rename(SpecItem item, string newTitle)
    {
        var t = Sanitize(newTitle);
        if (t == item.Title)
        {
            return false;
        }

        item.Title = t;
        item.Modified = true;
        return true;
    }

    public bool SetKind(SpecItem item, SpecItemKind newKind)
    {
        var kind = item.IsCheckbox && newKind == SpecItemKind.Section ? InferredKind(item) : newKind;
        if (kind == item.Kind)
        {
            return false;
        }

        item.Kind = kind;
        item.PrefixRaw = PrefixFor(kind, InferredKind(item));
        item.ExplicitKind = item.PrefixRaw.Length > 0;
        item.Modified = true;
        return true;
    }

    // ---------------------------------------------------------------- adding (R5.1, R5.2)

    // Adds a sibling directly after anchor with the same structure (heading or task-list line). With no
    // anchor, adds a top-level item at the end of the document: a heading when the document has top-level
    // headings, otherwise a task-list line.
    public SpecItem AddSibling(SpecItem? anchor, string title, SpecItemKind kind)
    {
        if (anchor is null)
        {
            var asHeading = Document.Root.ChildItems.Any(i => i.IsHeading);
            return AddChild(Document.Root, title, kind, asHeading);
        }

        var parent = anchor.Parent ?? Document.Root;
        var index = parent.Children.IndexOf(anchor) + 1;
        var item = anchor.Style switch
        {
            HeadingStyle s => NewHeading(s.Level, s.Leading, title, kind, s.HasCheckbox),
            CheckboxStyle s => NewCheckbox(s.Indent, s.Marker, title, kind, parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task),
            _ => throw new InvalidOperationException($"Unknown item style {anchor.Style}."),
        };

        if (anchor.IsCheckbox)
        {
            // Keep blank lines that separated the anchor's subtree from what follows at the end of the new item.
            var trailing = TakeTrailingBlanks(anchor);
            parent.AddChild(item, index);
            foreach (var t in trailing)
            {
                item.AddChild(t);
            }
        }
        else
        {
            var at = index;
            if (!EndsWithBlank(anchor))
            {
                parent.AddChild(Blank(), at++);
            }

            parent.AddChild(item, at);
            if (at + 1 < parent.Children.Count && parent.Children[at + 1] is SpecItem { IsHeading: true })
            {
                item.AddChild(Blank());
            }
        }

        Document.StructureModified = true;
        return item;
    }

    // Whether AddChild(parent, ..., asHeading: true) would really add a heading.
    public static bool CanAddChildAsHeading(SpecItem parent) =>
        parent.Style is HeadingStyle { Level: < 6 };

    // Adds a child under parent. asHeading is only honoured when parent is a heading (or the root).
    public SpecItem AddChild(SpecItem parent, string title, SpecItemKind kind, bool asHeading)
    {
        var parentIsHeading = parent.IsHeading; // root is a level-0 heading
        SpecItem item;
        var parentLevel = (parent.Style as HeadingStyle)?.Level ?? 6;
        if (asHeading && parentIsHeading && parentLevel < 6)
        {
            // Appended at the end of the section, so it must not be deeper than the last sub-heading (or it would nest in it).
            var sibling = parent.ChildItems.LastOrDefault(i => i.IsHeading)?.Style as HeadingStyle;
            var level = sibling?.Level ?? parentLevel + 1;
            item = NewHeading(level, string.Empty, title, kind, sibling?.HasCheckbox ?? false);
            var trailing = LastLineOf(parent);
            if (trailing is not null && !string.IsNullOrWhiteSpace(trailing))
            {
                parent.AddChild(Blank());
            }

            parent.AddChild(item);
        }
        else
        {
            var existing = parent.ChildItems.FirstOrDefault(i => i.IsCheckbox)?.Style as CheckboxStyle;
            var style = existing ?? parent.Style switch
            {
                CheckboxStyle ps => new CheckboxStyle(ps.Indent + new string(' ', ps.Marker.Length + 1), "-"),
                _ => new CheckboxStyle(string.Empty, "-"),
            };
            item = NewCheckbox(style.Indent, style.Marker, title, kind, parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task);

            // Task-list lines of a heading must precede its sub-headings; insert before trailing blank lines.
            var index = parent.Children.FindIndex(n => n is SpecItem { IsHeading: true });
            if (index < 0)
            {
                index = parent.Children.Count;
            }

            while (index > 0 && parent.Children[index - 1] is TextLine t && string.IsNullOrWhiteSpace(t.Text))
            {
                index--;
            }

            switch (index > 0 ? parent.Children[index - 1] : null)
            {
                case SpecItem prev:
                {
                    // After another task-list subtree: take over its trailing blank lines so the list stays tight.
                    var trailing = TakeTrailingBlanks(prev);
                    parent.AddChild(item, index);
                    foreach (var t in trailing)
                    {
                        item.AddChild(t);
                    }

                    break;
                }

                case TextLine prev when parentIsHeading && !string.IsNullOrWhiteSpace(prev.Text):
                    // After a paragraph: separate the new list from it.
                    parent.AddChild(Blank(), index);
                    parent.AddChild(item, index + 1);
                    break;

                default:
                    parent.AddChild(item, index);
                    break;
            }
        }

        Document.StructureModified = true;
        return item;
    }

    // ---------------------------------------------------------------- notes

    // specs/spec-closed-loop R3.7: a line of text under the item, after any notes it already has and
    // before its subtasks, indented to sit under the item's title so it re-parses as the item's own.
    public void AddNote(SpecItem item, string note)
    {
        var text = LineBreaks.Replace(note, " ").Trim();
        if (text.Length == 0)
        {
            return;
        }

        var indent = item.Style is CheckboxStyle box ? box.Indent + new string(' ', box.Marker.Length + 1) : string.Empty;
        var index = item.Children.FindIndex(c => c is SpecItem);
        index = index < 0 ? item.Children.Count : index;
        while (index > 0 && item.Children[index - 1] is TextLine line && string.IsNullOrWhiteSpace(line.Text))
        {
            index--;
        }

        var cr = Document.LineSeparator == "\r\n" ? "\r" : string.Empty;
        item.AddChild(new TextLine(indent + text + cr), index);
        Document.StructureModified = true;
    }

    // ---------------------------------------------------------------- deleting (R5.4)

    public void Delete(SpecItem item)
    {
        var parent = item.Parent;
        if (parent is null)
        {
            return;
        }

        var index = parent.Children.IndexOf(item);
        var trailing = item.IsCheckbox ? TakeTrailingBlanks(item) : [];
        parent.Children.RemoveAt(index);
        for (var i = trailing.Count - 1; i >= 0; i--)
        {
            parent.AddChild(trailing[i], index);
        }

        item.Parent = null;
        Document.StructureModified = true;
    }

    // ---------------------------------------------------------------- moving (R5.5)

    public bool CanMove(SpecItem item, bool up) => SwapPartner(item, up) is not null;

    public bool Move(SpecItem item, bool up)
    {
        var other = SwapPartner(item, up);
        if (other is null)
        {
            return false;
        }

        var parent = item.Parent!;
        var (first, second) = up ? (other, item) : (item, other);
        var firstTrailing = first.IsCheckbox ? TakeTrailingBlanks(first) : [];
        var secondTrailing = second.IsCheckbox ? TakeTrailingBlanks(second) : [];
        var i = parent.Children.IndexOf(first);
        var j = parent.Children.IndexOf(second);
        parent.Children[i] = second;
        parent.Children[j] = first;

        // Blank lines stay where they were in the text: whatever is now first gets the old first's trailing blanks.
        foreach (var t in firstTrailing)
        {
            second.AddChild(t);
        }

        foreach (var t in secondTrailing)
        {
            first.AddChild(t);
        }

        if (first.IsHeading)
        {
            EnsureHeadingSeparated(parent);
        }

        Document.StructureModified = true;
        return true;
    }

    private static SpecItem? SwapPartner(SpecItem item, bool up)
    {
        var parent = item.Parent;
        if (parent is null)
        {
            return null;
        }

        var siblings = parent.ChildItems.Where(i => i.IsHeading == item.IsHeading).ToList();
        var idx = siblings.IndexOf(item) + (up ? -1 : 1);
        return idx >= 0 && idx < siblings.Count ? siblings[idx] : null;
    }

    // After swapping heading sections, make sure every heading sibling is preceded by a blank line.
    private void EnsureHeadingSeparated(SpecItem parent)
    {
        for (var i = 1; i < parent.Children.Count; i++)
        {
            if (parent.Children[i] is SpecItem { IsHeading: true })
            {
                var prevLast = LastLineOfNode(parent.Children[i - 1]);
                if (prevLast is not null && !string.IsNullOrWhiteSpace(prevLast))
                {
                    if (parent.Children[i - 1] is SpecItem prev)
                    {
                        DeepestLast(prev).AddChild(Blank());
                    }
                    else
                    {
                        parent.AddChild(Blank(), i);
                        i++;
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- indent / outdent (R5.6)

    // The task-list sibling item would become a child of, or null when it cannot be indented.
    private static SpecItem? IndentTarget(SpecItem item)
    {
        if (!item.IsCheckbox || item.Parent is not { } parent)
        {
            return null;
        }

        var index = parent.Children.IndexOf(item) - 1;
        return index >= 0 && parent.Children[index] is SpecItem { IsCheckbox: true } prev ? prev : null;
    }

    public bool CanIndent(SpecItem item) => IndentTarget(item) is not null;

    public bool CanOutdent(SpecItem item) => item.IsCheckbox && item.Parent?.IsCheckbox == true;

    // Makes item the last child of the task-list sibling directly above it.
    public bool Indent(SpecItem item)
    {
        var target = IndentTarget(item);
        if (target is null)
        {
            return false;
        }

        var ts = (CheckboxStyle)target.Style;
        var childIndent = (target.ChildItems.FirstOrDefault(i => i.IsCheckbox)?.Style as CheckboxStyle)?.Indent
            ?? ts.Indent + new string(' ', ts.Marker.Length + 1);
        var oldInferred = InferredKind(item);
        item.Parent!.Children.Remove(item);
        target.AddChild(item);
        Reindent(item, SpecParser.IndentWidth(childIndent) - SpecParser.IndentWidth(((CheckboxStyle)item.Style).Indent));
        AdoptInferredKind(item, oldInferred);
        Document.StructureModified = true;
        return true;
    }

    // Makes item the next sibling of its task-list parent, after that parent's whole subtree.
    public bool Outdent(SpecItem item)
    {
        if (!CanOutdent(item))
        {
            return false;
        }

        var parent = item.Parent!;
        if (parent.Parent is not { } grand)
        {
            return false;
        }

        var oldInferred = InferredKind(item);

        // Blank lines stay where they are in the text, as for delete / move.
        var index = parent.Children.IndexOf(item);
        var ownTrailing = TakeTrailingBlanks(item);
        parent.Children.RemoveAt(index);
        for (var i = ownTrailing.Count - 1; i >= 0; i--)
        {
            parent.AddChild(ownTrailing[i], index);
        }

        var parentTrailing = TakeTrailingBlanks(parent);
        grand.AddChild(item, grand.Children.IndexOf(parent) + 1);
        foreach (var t in parentTrailing)
        {
            DeepestLast(item).AddChild(t);
        }

        var ps = (CheckboxStyle)parent.Style;
        Reindent(item, SpecParser.IndentWidth(ps.Indent) - SpecParser.IndentWidth(((CheckboxStyle)item.Style).Indent));
        AdoptInferredKind(item, oldInferred);
        Document.StructureModified = true;
        return true;
    }

    // Shifts the item line, all descendant lines and every non-blank owned text line by delta columns.
    private static void Reindent(SpecItem item, int delta)
    {
        var s = (CheckboxStyle)item.Style;
        item.Style = s with { Indent = new string(' ', Math.Max(0, SpecParser.IndentWidth(s.Indent) + delta)) };
        item.Modified = true;
        for (var i = 0; i < item.Children.Count; i++)
        {
            switch (item.Children[i])
            {
                case SpecItem c:
                    Reindent(c, delta);
                    break;
                case TextLine c when !string.IsNullOrWhiteSpace(c.Text):
                    var body = c.Text.TrimStart(' ', '\t');
                    var width = SpecParser.IndentWidth(c.Text);
                    item.Children[i] = new TextLine(new string(' ', Math.Max(0, width + delta)) + body) { Parent = item };
                    break;
            }
        }
    }

    // An item without an explicit kind follows the kind inferred for its new position (Task <-> Subtask).
    private static void AdoptInferredKind(SpecItem item, SpecItemKind oldInferred)
    {
        if (item.PrefixRaw.Length == 0 && item.Kind == oldInferred)
        {
            item.Kind = InferredKind(item);
        }
    }

    // ---------------------------------------------------------------- helpers

    public static SpecItemKind InferredKind(SpecItem item) =>
        item.IsHeading ? SpecItemKind.Section
        : item.Parent?.IsCheckbox == true ? SpecItemKind.Subtask
        : SpecItemKind.Task;

    private static string PrefixFor(SpecItemKind kind, SpecItemKind inferred) =>
        kind == inferred || kind.Prefix() is not { } prefix ? string.Empty : prefix + ": ";

    private static SpecItem NewHeading(int level, string leading, string title, SpecItemKind kind, bool withCheckbox) =>
        new(
            new HeadingStyle(level, leading, withCheckbox),
            kind,
            Sanitize(title),
            withCheckbox ? false : null,
            PrefixFor(kind, SpecItemKind.Section));

    private static SpecItem NewCheckbox(string indent, string marker, string title, SpecItemKind kind, SpecItemKind inferred)
    {
        var k = kind == SpecItemKind.Section ? inferred : kind;
        return new SpecItem(new CheckboxStyle(indent, marker), k, Sanitize(title), false, PrefixFor(k, inferred));
    }

    private static string Sanitize(string s) => LineBreaks.Replace(s, " ").Trim();

    private static SpecItem DeepestLast(SpecItem item) =>
        item.Children.Count > 0 && item.Children[^1] is SpecItem last ? DeepestLast(last) : item;

    // Removes blank text lines at the very end of item's subtree and returns them in order.
    private static List<TextLine> TakeTrailingBlanks(SpecItem item)
    {
        var result = new List<TextLine>();
        while (true)
        {
            var owner = DeepestLast(item);
            if (owner.Children.Count > 0 && owner.Children[^1] is TextLine last && string.IsNullOrWhiteSpace(last.Text))
            {
                owner.Children.RemoveAt(owner.Children.Count - 1);
                result.Insert(0, last);
            }
            else
            {
                break;
            }
        }

        return result;
    }

    private static bool EndsWithBlank(SpecItem item) => LastLineOf(item) is { } line && string.IsNullOrWhiteSpace(line);

    private static string? LastLineOf(SpecItem item) =>
        (item.Children.Count > 0 ? LastLineOfNode(item.Children[^1]) : null) ?? item.OriginalLine;

    private static string? LastLineOfNode(SpecNode node) => node switch
    {
        TextLine t => t.Text,
        SpecItem i => LastLineOf(i) ?? SpecSerializer.RenderLine(i),
        _ => null,
    };
}

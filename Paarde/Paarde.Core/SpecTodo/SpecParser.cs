using System.Text.RegularExpressions;

namespace Paarde.Core.SpecTodo;

// Parses Markdown into a SpecDocument (specs/spec-todo "Spec format"). A C# port of the
// SpecToToDoList Rider plugin's SpecParser; keep the two in step.
//
// Every source line becomes exactly one node (a SpecItem or a TextLine) and the pre-order
// traversal of the tree reproduces the lines in order, which makes the round-trip invariant
// (NFR-2) hold by construction.
public static class SpecParser
{
    // A second guard behind the patterns themselves: on a timeout the line is kept as opaque text.
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    private const RegexOptions Options = RegexOptions.CultureInvariant;

    // Trailing whitespace is trimmed in code, not with a lazy `(.*?)[ \t]*$`, which backtracks
    // quadratically on long lines (NFR-3).
    private static readonly Regex Heading = new(@"^( {0,3})(#{1,6})(?:[ \t]+(.*))?\z", Options, MatchTimeout);
    private static readonly Regex Checkbox = new(@"^([ \t]*)([-*+]|\d{1,9}[.)])[ \t]+\[([ xX])\](?:[ \t]+(.*))?\z", Options, MatchTimeout);
    // SF-13: a plain bullet or numbered item. Needs some content, so "-" alone stays text.
    private static readonly Regex PlainList = new(@"^([ \t]*)([-*+]|\d{1,9}[.)])[ \t]+(\S.*)\z", Options, MatchTimeout);
    private static readonly Regex ThematicBreak = new(@"^ {0,3}(?:(?:-[ \t]*){3,}|(?:\*[ \t]*){3,}|(?:_[ \t]*){3,})\z", Options, MatchTimeout);
    private static readonly Regex HeadingCheckbox = new(@"^\[([ xX])\](?:[ \t]+(.*))?\z", Options, MatchTimeout);
    private static readonly Regex Fence = new(@"^ {0,3}(`{3,}|~{3,})", Options, MatchTimeout);
    private static readonly Regex KindPrefix = new(
        @"^(?:\*\*|__)?(epic|feature|story|task|sub-?task|bug|chore|milestone)" +
        @"(?:(?:\*\*|__)?[ \t]*:[ \t]*(?:\*\*|__)?|[ \t]+[-–—][ \t]+)[ \t]*",
        Options | RegexOptions.IgnoreCase,
        MatchTimeout);

    public static SpecDocument Parse(string text)
    {
        var lineSeparator = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var trailingNewline = text.EndsWith('\n');
        var rawLines = text.Length == 0 ? [] : text.Split('\n');
        var lineCount = trailingNewline ? rawLines.Length - 1 : rawLines.Length;

        var root = SpecDocument.NewRoot();
        var stack = new List<SpecItem> { root };
        string? fence = null;

        for (var lineNo = 0; lineNo < lineCount; lineNo++)
        {
            var raw = rawLines[lineNo];
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var top = stack[^1];

            if (fence is not null)
            {
                top.AddChild(new TextLine(raw));
                var close = TryMatch(Fence, line);
                if (close is not null)
                {
                    var marker = close.Groups[1].Value;
                    if (marker[0] == fence[0] && marker.Length >= fence.Length &&
                        string.IsNullOrWhiteSpace(line[(close.Index + close.Length)..]))
                    {
                        fence = null;
                    }
                }

                continue;
            }

            var open = TryMatch(Fence, line);
            if (open is not null)
            {
                // A fence closes any open task-list context when it is not indented under it.
                PopCheckboxesForIndent(stack, IndentWidth(line));
                stack[^1].AddChild(new TextLine(raw));
                fence = open.Groups[1].Value;
                continue;
            }

            var heading = TryMatch(Heading, line);
            if (heading is not null)
            {
                var level = heading.Groups[2].Length;
                while (stack.Count > 1 && !(stack[^1].Style is HeadingStyle s && s.Level < level))
                {
                    stack.RemoveAt(stack.Count - 1);
                }

                var content = heading.Groups[3].Value.TrimEnd(' ', '\t');
                bool? isChecked = null;
                var checkedChar = 'x';
                var box = TryMatch(HeadingCheckbox, content);
                if (box is not null)
                {
                    checkedChar = box.Groups[1].Value[0];
                    isChecked = checkedChar != ' ';
                    content = box.Groups[2].Value;
                }

                var (kind, prefix, title) = SplitKind(content, SpecItemKind.Section);
                var item = new SpecItem(
                    new HeadingStyle(level, heading.Groups[1].Value, isChecked is not null),
                    kind, title, isChecked, prefix, originalLine: raw, sourceLine: lineNo);
                if (isChecked == true)
                {
                    item.CheckedChar = checkedChar;
                }

                stack[^1].AddChild(item);
                stack.Add(item);
                continue;
            }

            var checkbox = TryMatch(Checkbox, line);
            if (checkbox is not null)
            {
                var indent = checkbox.Groups[1].Value;
                PopCheckboxesForIndent(stack, IndentWidth(indent));
                var parent = stack[^1];
                var defaultKind = parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task;
                var (kind, prefix, title) = SplitKind(checkbox.Groups[4].Value, defaultKind);
                var c = checkbox.Groups[3].Value[0];
                var item = new SpecItem(
                    new CheckboxStyle(indent, checkbox.Groups[2].Value),
                    kind, title, c != ' ', prefix, originalLine: raw, sourceLine: lineNo);
                if (c != ' ')
                {
                    item.CheckedChar = c;
                }

                parent.AddChild(item);
                stack.Add(item);
                continue;
            }

            // SF-13: a plain list item is an open item without a box - unless it sits under a real
            // task-list item, where plain bullets are that task's notes, not subtasks.
            var plain = TryMatch(ThematicBreak, line) is null ? TryMatch(PlainList, line) : null;
            if (plain is not null)
            {
                var indent = plain.Groups[1].Value;
                PopCheckboxesForIndent(stack, IndentWidth(indent));
                var parent = stack[^1];
                if (parent.Style is not CheckboxStyle { HasBox: true })
                {
                    var defaultKind = parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task;
                    var (kind, prefix, title) = SplitKind(plain.Groups[3].Value.TrimEnd(' ', '\t'), defaultKind);
                    var item = new SpecItem(
                        new CheckboxStyle(indent, plain.Groups[2].Value, HasBox: false),
                        kind, title, false, prefix, originalLine: raw, sourceLine: lineNo);
                    parent.AddChild(item);
                    stack.Add(item);
                    continue;
                }
            }

            // Opaque text (SF-10). Blank lines stay with the current owner; non-blank text that is
            // not indented deeper than the open task-list item ends that item's ownership.
            if (!string.IsNullOrWhiteSpace(line))
            {
                PopCheckboxesForIndent(stack, IndentWidth(line));
            }

            stack[^1].AddChild(new TextLine(raw));
        }

        return new SpecDocument(root, lineSeparator, trailingNewline);
    }

    // Pops task-list items whose indentation is >= width; they cannot own a line at that indentation.
    private static void PopCheckboxesForIndent(List<SpecItem> stack, int width)
    {
        while (stack.Count > 1 && stack[^1].Style is CheckboxStyle s && IndentWidth(s.Indent) >= width)
        {
            stack.RemoveAt(stack.Count - 1);
        }
    }

    // Width of the leading whitespace; a tab advances to the next multiple of 4.
    public static int IndentWidth(string s)
    {
        var width = 0;
        foreach (var ch in s)
        {
            switch (ch)
            {
                case ' ':
                    width++;
                    break;
                case '\t':
                    width += 4 - (width % 4);
                    break;
                default:
                    return width;
            }
        }

        return width;
    }

    public static (SpecItemKind Kind, string PrefixRaw, string Title) SplitKind(string content, SpecItemKind defaultKind)
    {
        var m = TryMatch(KindPrefix, content);
        if (m is null || SpecItemKindInfo.FromPrefix(m.Groups[1].Value) is not { } kind)
        {
            return (defaultKind, string.Empty, content);
        }

        var title = content[(m.Index + m.Length)..];
        if (title.Length == 0 && !m.Value.Contains(':', StringComparison.Ordinal))
        {
            return (defaultKind, string.Empty, content);
        }

        return (kind, m.Value, title);
    }

    private static Match? TryMatch(Regex regex, string input)
    {
        try
        {
            var m = regex.Match(input);
            return m.Success ? m : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}

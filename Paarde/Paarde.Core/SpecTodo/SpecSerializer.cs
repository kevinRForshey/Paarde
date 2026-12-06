using System.Text;

namespace Paarde.Core.SpecTodo;

// Turns a SpecDocument back into text, regenerating only modified item lines (R6.2, NFR-2).
// A C# port of the SpecToToDoList Rider plugin's SpecSerializer; keep the two in step.
public static class SpecSerializer
{
    public static string Serialize(SpecDocument doc)
    {
        var lines = Lines(doc);
        var sb = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                sb.Append('\n');
            }

            sb.Append(lines[i]);
        }

        if (doc.TrailingNewline && lines.Count > 0)
        {
            sb.Append('\n');
        }

        return sb.ToString();
    }

    // Lines in document order (each ends with '\r' in CRLF documents).
    public static IReadOnlyList<string> Lines(SpecDocument doc)
    {
        var output = new List<string>();
        var cr = doc.LineSeparator == "\r\n" ? "\r" : string.Empty;
        Visit(doc.Root, output, cr);
        return output;
    }

    private static void Visit(SpecItem item, List<string> output, string cr)
    {
        foreach (var child in item.Children)
        {
            switch (child)
            {
                case TextLine text:
                    output.Add(text.Text);
                    break;
                case SpecItem childItem:
                    output.Add(!childItem.Modified && childItem.OriginalLine is not null
                        ? childItem.OriginalLine
                        : RenderLine(childItem) + cr);
                    Visit(childItem, output, cr);
                    break;
            }
        }
    }

    // Renders an item's own line, without line terminator.
    public static string RenderLine(SpecItem item)
    {
        var box = item.Checked switch
        {
            true => $"[{item.CheckedChar}] ",
            false when WritesBox(item) => "[ ] ",
            _ => string.Empty,
        };

        var line = item.Style switch
        {
            HeadingStyle h => h.Leading + new string('#', Math.Clamp(h.Level, 1, 6)) + " " + box + item.PrefixRaw + item.Title,
            CheckboxStyle c => c.Indent + c.Marker + " " + box + item.PrefixRaw + item.Title,
            _ => throw new InvalidOperationException($"Unknown item style {item.Style}."),
        };

        return line.TrimEnd();
    }

    // Whether an unchecked item's line carries a box. A plain list item (SF-13) doesn't - unless its
    // parent's line has one, since the parser reads plain bullets under a task as its notes.
    private static bool WritesBox(SpecItem item) => item.Style switch
    {
        CheckboxStyle { HasBox: true } => true,
        CheckboxStyle => item.Parent is { IsCheckbox: true } parent && (parent.Checked == true || WritesBox(parent)),
        _ => true,
    };
}

using System.Text.RegularExpressions;

using Paarde.Core.Models;

namespace Paarde.Core.Helpers;

// Splits a whole Markdown document into blocks for the Spec ToDo page's preview: ATX headings,
// paragraphs (soft-wrapped lines joined), nested bullet / numbered / task-list items, fenced code,
// block quotes, rules, pipe tables and YAML front matter (shown as code). Inline content goes
// through MarkdownInlineParser; links show their text. Not a CommonMark implementation - it covers
// what specs and task lists use, and every block keeps its source lines so the preview can follow
// the checklist's selection.
public static partial class MarkdownBlockParser
{
    public static IReadOnlyList<MarkdownBlock> Parse(string? text)
    {
        var blocks = new List<MarkdownBlock>();
        if (string.IsNullOrEmpty(text))
        {
            return blocks;
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var i = 0;

        if (lines[0].Trim() == "---")
        {
            var end = Array.FindIndex(lines, 1, l => l.Trim() is "---" or "...");
            if (end > 0)
            {
                blocks.Add(Code(0, end, lines[1..end]));
                i = end + 1;
            }
        }

        // Indent (in columns) of each open list level, so nesting follows the source.
        var listIndents = new List<int>();

        while (i < lines.Length)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (trimmed.Length == 0)
            {
                i++;
                continue;
            }

            if (FenceRegex().Match(line) is { Success: true } fence)
            {
                var marker = fence.Groups["fence"].Value;
                var start = i;
                var body = new List<string>();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith(marker, StringComparison.Ordinal))
                {
                    body.Add(lines[i]);
                    i++;
                }

                blocks.Add(Code(start, Math.Min(i, lines.Length - 1), body));
                i++; // the closing fence
                listIndents.Clear();
                continue;
            }

            if (HeadingRegex().Match(line) is { Success: true } heading)
            {
                blocks.Add(new MarkdownBlock(
                    MarkdownBlockKind.Heading, i, i, heading.Groups["hashes"].Length,
                    Spans(heading.Groups["text"].Value.TrimEnd('#', ' ', '\t'))));
                listIndents.Clear();
                i++;
                continue;
            }

            if (RuleRegex().IsMatch(line))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Rule, i, i, 0, []));
                listIndents.Clear();
                i++;
                continue;
            }

            if (ListRegex().Match(line) is { Success: true } list)
            {
                var indent = Columns(list.Groups["indent"].Value);
                while (listIndents.Count > 0 && listIndents[^1] > indent)
                {
                    listIndents.RemoveAt(listIndents.Count - 1);
                }

                if (listIndents.Count == 0 || listIndents[^1] < indent)
                {
                    listIndents.Add(indent);
                }

                var bullet = list.Groups["bullet"].Value;
                var box = list.Groups["box"];
                bool? isChecked = box.Success ? box.Value is "x" or "X" : null;
                var content = list.Groups["content"].Value;
                var start = i;
                i++;

                // Continuation lines: indented text that doesn't start a block of its own.
                while (i < lines.Length && lines[i].Trim().Length > 0 && char.IsWhiteSpace(lines[i][0])
                       && !StartsBlock(lines[i]))
                {
                    content += " " + lines[i].Trim();
                    i++;
                }

                blocks.Add(new MarkdownBlock(
                    MarkdownBlockKind.ListItem, start, i - 1, listIndents.Count - 1, Spans(content),
                    Marker: char.IsDigit(bullet[0]) ? bullet : "•",
                    Checked: isChecked));
                continue;
            }

            listIndents.Clear();

            if (trimmed.StartsWith('>'))
            {
                var start = i;
                var parts = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('>'))
                {
                    parts.Add(lines[i].TrimStart()[1..].Trim());
                    i++;
                }

                blocks.Add(new MarkdownBlock(
                    MarkdownBlockKind.Quote, start, i - 1, 0, Spans(string.Join(" ", parts.Where(p => p.Length > 0)))));
                continue;
            }

            if (trimmed.StartsWith('|'))
            {
                var rows = new List<(int Line, string[] Cells)>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('|'))
                {
                    rows.Add((i, Cells(lines[i])));
                    i++;
                }

                var hasHeader = rows.Count > 1 && rows[1].Cells.All(c => TableDividerRegex().IsMatch(c));
                for (var r = 0; r < rows.Count; r++)
                {
                    if (hasHeader && r == 1)
                    {
                        continue;
                    }

                    var spans = new List<MarkdownSpan>();
                    foreach (var cell in rows[r].Cells)
                    {
                        if (spans.Count > 0)
                        {
                            spans.Add(new MarkdownSpan(MarkdownSpanKind.Text, MarkdownBlock.CellSeparator));
                        }

                        spans.AddRange(Spans(cell));
                    }

                    blocks.Add(new MarkdownBlock(
                        MarkdownBlockKind.TableRow, rows[r].Line, rows[r].Line, 0, spans, IsHeader: hasHeader && r == 0));
                }

                continue;
            }

            // A paragraph: following lines until a blank line or another block starts.
            var paragraphStart = i;
            var paragraph = trimmed;
            i++;
            while (i < lines.Length && lines[i].Trim().Length > 0 && !StartsBlock(lines[i]))
            {
                paragraph += " " + lines[i].Trim();
                i++;
            }

            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, paragraphStart, i - 1, 0, Spans(paragraph)));
        }

        return blocks;
    }

    // The index of the block a 0-based source line falls in, or -1.
    public static int IndexOfLine(IReadOnlyList<MarkdownBlock> blocks, int line)
    {
        if (line < 0)
        {
            return -1;
        }

        for (var b = blocks.Count - 1; b >= 0; b--)
        {
            if (blocks[b].Line <= line)
            {
                return line <= blocks[b].EndLine ? b : -1;
            }
        }

        return -1;
    }

    private static bool StartsBlock(string line) =>
        HeadingRegex().IsMatch(line) || ListRegex().IsMatch(line) || FenceRegex().IsMatch(line)
        || RuleRegex().IsMatch(line) || line.TrimStart().StartsWith('>') || line.TrimStart().StartsWith('|');

    private static MarkdownBlock Code(int start, int end, IEnumerable<string> body) =>
        new(MarkdownBlockKind.Code, start, end, 0, [], Text: string.Join("\n", body));

    private static IReadOnlyList<MarkdownSpan> Spans(string text) =>
        MarkdownInlineParser.ParseSpans(LinkRegex().Replace(text, m => m.Groups["text"].Value));

    private static string[] Cells(string row)
    {
        var trimmed = row.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed.Split('|').Select(c => c.Trim()).ToArray();
    }

    private static int Columns(string indent) => indent.Sum(c => c == '\t' ? 4 : 1);

    [GeneratedRegex(@"^ {0,3}(?<hashes>#{1,6})(?:[ \t]+(?<text>.*))?$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<bullet>[-*+]|\d{1,9}[.)])[ \t]+(?:\[(?<box>[ xX])\](?:[ \t]+|$))?(?<content>.*)$")]
    private static partial Regex ListRegex();

    [GeneratedRegex(@"^[ \t]*(?<fence>```+|~~~+)")]
    private static partial Regex FenceRegex();

    [GeneratedRegex(@"^ {0,3}(?:(?:-[ \t]*){3,}|(?:\*[ \t]*){3,}|(?:_[ \t]*){3,})$")]
    private static partial Regex RuleRegex();

    [GeneratedRegex(@"^:?-+:?$")]
    private static partial Regex TableDividerRegex();

    [GeneratedRegex(@"!?\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkRegex();
}

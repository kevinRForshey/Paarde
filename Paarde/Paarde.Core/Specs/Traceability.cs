using System.Text.RegularExpressions;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// specs/sdd-workflow R5.1: the requirement IDs a requirements.md defines. An ID is defined where it
// starts a heading (### R5 — Traceability) or a list item (- **R5.1** ...), outside code fences.
public sealed partial class RequirementIndex
{
    private readonly HashSet<string> _defined;
    private readonly HashSet<string> _known;

    private readonly Dictionary<string, string> _texts;

    private readonly Dictionary<string, int> _lines;

    private readonly HashSet<string> _parents;

    private readonly Dictionary<string, string> _fullTexts;

    private RequirementIndex(
        IReadOnlyList<string> ids,
        Dictionary<string, string>? texts = null,
        IReadOnlyList<RequirementDefinition>? definitions = null,
        Dictionary<string, string>? fullTexts = null)
    {
        Ids = ids;
        _texts = texts ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _fullTexts = fullTexts ?? _texts;
        Definitions = definitions ?? [];
        _lines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in Definitions)
        {
            _lines.TryAdd(definition.Id, definition.Line);
        }

        _defined = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        _known = new HashSet<string>(ids.SelectMany(SelfAndAncestors), StringComparer.OrdinalIgnoreCase);
        _parents = new HashSet<string>(ids.Select(ParentOf).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        Leaves = ids.Where(id => IsImplementable(id) && !_parents.Contains(id)).ToList();
    }

    public static RequirementIndex Empty { get; } = new([]);

    // Every defined ID, in document order.
    public IReadOnlyList<string> Ids { get; }

    // The R-numbered requirements with no defined children: the ones coverage is counted over.
    // AC- and NFR- items are excluded because no single task implements them.
    public IReadOnlyList<string> Leaves { get; }

    // specs/spec-closed-loop R1.2, R1.3.1: every definition in document order, duplicates included,
    // with its 1-based line, so the quality check can point at the line and find a second "R2".
    public IReadOnlyList<RequirementDefinition> Definitions { get; }

    public bool IsDefined(string id) => _defined.Contains(id);

    // True when another defined ID is a direct child of this one (R2 when R2.1 is defined).
    public bool HasDefinedChildren(string id) => _parents.Contains(id);

    // The 1-based line of the ID's first definition; 0 when it isn't defined.
    public int LineOf(string id) => _lines.TryGetValue(id, out var line) ? line : 0;

    // specs/enforced-code-review R3.11: the text on the line that defines an ID, without its
    // Markdown ("**R2.3** The checkbox lives..." → "The checkbox lives..."). Empty when the line is
    // only the ID.
    public string TextOf(string id) => _texts.TryGetValue(id, out var text) ? text : string.Empty;

    // Defined, or the parent of something defined (R2 when only R2.1 has its own line).
    // Also known: a child of a defined requirement whose own items aren't labelled (### R2 with a
    // numbered list below it, cited as R2.2).
    // specs/spec-closed-loop R3.1: the ID's whole text, its wrapped lines included, with runs of
    // whitespace collapsed and HTML comments dropped, so re-wrapping a paragraph doesn't change it.
    public string FullTextOf(string id) => _fullTexts.TryGetValue(id, out var text) ? text : string.Empty;

    public bool IsKnown(string id) => _known.Contains(id) || SelfAndAncestors(id).Any(_defined.Contains);

    public static RequirementIndex Parse(string requirementsMarkdown)
    {
        var ids = new List<string>();
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var definitions = new List<RequirementDefinition>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? fence = null;
        var lineNumber = 0;
        var lines = requirementsMarkdown.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        foreach (var line in lines)
        {
            lineNumber++;
            var fenceMatch = FencePattern().Match(line);
            if (fenceMatch.Success)
            {
                var marker = fenceMatch.Groups[1].Value;
                if (fence is null)
                {
                    fence = marker;
                }
                else if (marker[0] == fence[0] && marker.Length >= fence.Length)
                {
                    fence = null;
                }

                continue;
            }

            if (fence is not null)
            {
                continue;
            }

            var match = DefinitionPattern().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var id = Normalize(match.Groups["id"].Value);
            var text = CleanText(line[(match.Index + match.Length)..]);
            definitions.Add(new RequirementDefinition(id, lineNumber, text));
            if (seen.Add(id))
            {
                ids.Add(id);
                texts[id] = text;
            }
        }

        var fullTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (fullTexts.ContainsKey(definition.Id))
            {
                continue;
            }

            var wrapped = SpecLintText.Continuation(lines, definition.Line).Select(n => lines[n - 1]);
            var joined = string.Join(' ', wrapped.Prepend(definition.Text));
            fullTexts[definition.Id] = CollapseWhitespace(joined.Contains("<!--", StringComparison.Ordinal) ? HtmlComment().Replace(joined, " ") : joined);
        }

        return new RequirementIndex(ids, texts, definitions, fullTexts);
    }

    // Runs of whitespace become one space, trimmed. A loop rather than a regex: it runs once per
    // requirement on every check (specs/spec-closed-loop NFR-2).
    private static string CollapseWhitespace(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = result.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                result.Append(' ');
                pendingSpace = false;
            }

            result.Append(c);
        }

        return result.ToString();
    }

    [GeneratedRegex(@"<!--.*?-->")]
    private static partial Regex HtmlComment();

    private static string CleanText(string rest)
    {
        var text = rest.Replace("**", string.Empty, StringComparison.Ordinal).Trim();
        text = text.TrimStart('—', '–', '-', ':', '.', ')', '_', ' ').Trim();
        return text.TrimEnd('_').Trim();
    }

    // R5.4: R2.1's parent is R2. AC- and NFR- IDs have no parent.
    public static string? ParentOf(string id)
    {
        if (!id.StartsWith('R') && !id.StartsWith('r'))
        {
            return null;
        }

        var dot = id.LastIndexOf('.');
        return dot > 0 ? id[..dot] : null;
    }

    public static IEnumerable<string> SelfAndAncestors(string id)
    {
        for (var current = id; current is not null; current = ParentOf(current))
        {
            yield return current;
        }
    }

    // One is the other, or an ancestor of it: R2 and R2.1 are related, R2.1 and R2.2 aren't.
    public static bool AreRelated(string a, string b) =>
        SelfAndAncestors(a).Contains(b, StringComparer.OrdinalIgnoreCase) ||
        SelfAndAncestors(b).Contains(a, StringComparer.OrdinalIgnoreCase);

    internal static bool IsImplementable(string id) => id.StartsWith('R') || id.StartsWith('r');

    internal static string Normalize(string id) => id.ToUpperInvariant();

    internal const string IdPattern = @"(?:R\d+(?:\.\d+)*|NFR-\d+|AC-\d+)";

    [GeneratedRegex(@"^\s{0,3}(`{3,}|~{3,})")]
    private static partial Regex FencePattern();

    [GeneratedRegex(@"^(?:\s{0,3}#{1,6}\s+|\s*(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?|\s*(?=\*\*))(?:\*\*|_)?(?<id>" + IdPattern + @")(?!\w|\.\d)")]
    private static partial Regex DefinitionPattern();
}

// specs/spec-closed-loop T1: one place an ID is defined. Line is 1-based.
public sealed record RequirementDefinition(string Id, int Line, string Text);

// specs/sdd-workflow R5.2, R5.4: which requirements the tasks cover, which they don't, and any
// references to requirements that don't exist.
public sealed partial class TraceabilityReport
{
    private TraceabilityReport(
        IReadOnlyDictionary<SpecItem, IReadOnlyList<string>> taskReferences,
        IReadOnlyList<string> covered,
        IReadOnlyList<string> uncovered,
        IReadOnlyList<(string Reference, SpecItem Task)> unknown)
    {
        TaskReferences = taskReferences;
        Covered = covered;
        Uncovered = uncovered;
        UnknownReferences = unknown;
    }

    // The references each task item makes, for the chips on the Tasks phase and the Build step.
    public IReadOnlyDictionary<SpecItem, IReadOnlyList<string>> TaskReferences { get; }

    // Leaf requirements some task covers, directly or through a parent (R5.4).
    public IReadOnlyList<string> Covered { get; }

    public IReadOnlyList<string> Uncovered { get; }

    public IReadOnlyList<(string Reference, SpecItem Task)> UnknownReferences { get; }

    public int RequirementCount => Covered.Count + Uncovered.Count;

    public bool HasGaps => Uncovered.Count > 0 || UnknownReferences.Count > 0;

    public IReadOnlyList<string> ReferencesOf(SpecItem task) =>
        TaskReferences.TryGetValue(task, out var refs) ? refs : [];

    public static TraceabilityReport Build(RequirementIndex index, SpecDocument tasks)
    {
        var perTask = new Dictionary<SpecItem, IReadOnlyList<string>>(ReferenceEqualityComparer.Instance);
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unknown = new List<(string, SpecItem)>();

        foreach (var item in tasks.AllItems().Where(i => i.HasOwnCheckbox))
        {
            var refs = ExtractReferences(item);
            if (refs.Count == 0)
            {
                continue;
            }

            perTask[item] = refs;
            foreach (var reference in refs)
            {
                referenced.Add(reference);
                if (!index.IsKnown(reference))
                {
                    unknown.Add((reference, item));
                }
            }
        }

        var covered = new List<string>();
        var uncovered = new List<string>();
        foreach (var leaf in index.Leaves)
        {
            var isCovered = RequirementIndex.SelfAndAncestors(leaf).Any(referenced.Contains) ||
                            referenced.Any(r => RequirementIndex.SelfAndAncestors(r).Contains(leaf, StringComparer.OrdinalIgnoreCase));
            (isCovered ? covered : uncovered).Add(leaf);
        }

        return new TraceabilityReport(perTask, covered, uncovered, unknown);
    }

    // R5.1: the IDs in the trailing _(R1.2, R3)_, (R1) or [R2.1] group of a task, which may sit on
    // the task's continuation lines. Without such a group, any ID in the title counts. Ranges such
    // as R2.3–R2.6 or AC-1–AC-3 expand to each ID in between.
    public static IReadOnlyList<string> ExtractReferences(SpecItem task)
    {
        var text = string.Join(' ', ContinuationLines(task).Prepend(task.Title));
        var trailing = TrailingGroupPattern().Match(text);
        if (trailing.Success && ParseReferenceList(trailing.Groups["refs"].Value) is { Count: > 0 } fromTrailing)
        {
            return fromTrailing;
        }

        // Notes after the group ("_(R2.1)_ — done 2026-10-23") leave the last emphasised group.
        var emphasised = EmphasisedGroupPattern().Matches(text);
        for (var i = emphasised.Count - 1; i >= 0; i--)
        {
            if (ParseReferenceList(emphasised[i].Groups["refs"].Value) is { Count: > 0 } fromGroup)
            {
                return fromGroup;
            }
        }

        return ParseReferenceList(task.Title);
    }

    internal static IReadOnlyList<string> ParseReferenceList(string text)
    {
        var result = new List<string>();
        foreach (Match match in ReferencePattern().Matches(text))
        {
            var from = RequirementIndex.Normalize(match.Groups["from"].Value);
            var to = match.Groups["to"].Success ? RequirementIndex.Normalize(match.Groups["to"].Value) : null;
            foreach (var id in to is null ? [from] : ExpandRange(from, to))
            {
                if (!result.Contains(id, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(id);
                }
            }
        }

        return result;
    }

    // R2.3–R2.6 → R2.3, R2.4, R2.5, R2.6. Ranges whose ends don't share a prefix, run backwards or
    // span more than 50 IDs keep just their two ends.
    private static IEnumerable<string> ExpandRange(string from, string to)
    {
        var (fromPrefix, fromNumber) = SplitLast(from);
        var (toPrefix, toNumber) = SplitLast(to);
        if (fromPrefix != toPrefix || toNumber < fromNumber || toNumber - fromNumber > 50)
        {
            return [from, to];
        }

        return Enumerable.Range(fromNumber, toNumber - fromNumber + 1).Select(n => fromPrefix + n);
    }

    private static (string Prefix, int Number) SplitLast(string id)
    {
        var cut = id.Length;
        while (cut > 0 && char.IsAsciiDigit(id[cut - 1]))
        {
            cut--;
        }

        return (id[..cut], int.Parse(id[cut..], System.Globalization.CultureInfo.InvariantCulture));
    }

    // The plain text lines straight after a task's first line: the wrapped rest of its title.
    private static IEnumerable<string> ContinuationLines(SpecItem task)
    {
        foreach (var child in task.Children)
        {
            if (child is not TextLine line || string.IsNullOrWhiteSpace(line.Text) || ListMarkerPattern().IsMatch(line.Text))
            {
                yield break;
            }

            yield return line.Text.Trim();
        }
    }

    [GeneratedRegex(@"[_*]?[(\[](?<refs>[^()\[\]]*)[)\]][_*]?\s*\.?\s*$")]
    private static partial Regex TrailingGroupPattern();

    [GeneratedRegex(@"_\((?<refs>[^()]*)\)_")]
    private static partial Regex EmphasisedGroupPattern();

    [GeneratedRegex(@"(?<![\w.-])(?<from>" + RequirementIndex.IdPattern + @")(?:\s*[–—-]\s*(?<to>" + RequirementIndex.IdPattern + @"))?(?![\w])", RegexOptions.IgnoreCase)]
    private static partial Regex ReferencePattern();

    [GeneratedRegex(@"^\s*(?:[-*+]|\d+[.)])\s")]
    private static partial Regex ListMarkerPattern();
}

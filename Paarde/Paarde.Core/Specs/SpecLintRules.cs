using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// specs/spec-closed-loop R1.3: the rules for requirements.md. Rule IDs are the requirement IDs
// that define them, so "<!-- paarde-ignore: R1.3.3 -->" names the rule the spec describes.
internal static partial class RequirementsRules
{
    public static IReadOnlyList<ILintRule> All { get; } =
        [new DuplicateId(), new MissingText(), new VagueTerm(), new NoAcceptanceCriteria(), Placeholders.Instance];

    // R1.3.1
    private sealed class DuplicateId : ILintRule
    {
        public string Id => "R1.3.1";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in context.OwnIndex.Definitions)
            {
                if (!first.TryAdd(definition.Id, definition.Line))
                {
                    yield return new LintFinding(Id, LintSeverity.Error, definition.Line,
                        $"{definition.Id} is already defined on line {first[definition.Id]}. Give this one a new ID.");
                }
            }
        }
    }

    // R1.3.2. A parent with defined children ("### R2" over "- R2.1 …") needs no text of its own,
    // and an ID whose text wraps onto the next line isn't empty.
    private sealed class MissingText : ILintRule
    {
        public string Id => "R1.3.2";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            var index = context.OwnIndex;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in index.Definitions)
            {
                if (!seen.Add(definition.Id) || definition.Text.Length > 0 || SpecLintText.HasChildren(index, definition.Id) ||
                    SpecLintText.Continuation(context.Lines, definition.Line).Any())
                {
                    continue;
                }

                yield return new LintFinding(Id, LintSeverity.Error, definition.Line,
                    $"{definition.Id} has no text. Say what it requires.");
            }
        }
    }

    // R1.3.3. Applied to each leaf definition (R, NFR and AC alike: "fast" is as vague in an NFR as
    // in an R) and its wrapped lines, never to context or goals prose. Quoted and code text is a
    // mention, not a use, so it's skipped.
    private sealed partial class VagueTerm : ILintRule
    {
        private static readonly FrozenSet<string> Terms = new[]
        {
            "fast", "quick", "quickly", "easy", "easily", "simple", "simply", "user-friendly", "intuitive",
            "appropriate", "appropriately", "as needed", "as appropriate", "if possible", "etc.", "and/or",
            "some", "several", "robust", "efficient", "efficiently", "flexible", "seamless", "seamlessly",
            "reasonable", "adequate", "sufficient", "optimal", "minimal", "normally", "usually",
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        public string Id => "R1.3.3";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            var index = context.OwnIndex;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in index.Definitions)
            {
                if (!seen.Add(definition.Id) || SpecLintText.HasChildren(index, definition.Id))
                {
                    continue;
                }

                var block = SpecLintText.Continuation(context.Lines, definition.Line).Prepend(definition.Line);
                foreach (var line in block)
                {
                    var text = SpecLintText.WithoutQuotesAndCode(context.Lines[line - 1]);
                    var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var term in FindTerms(text))
                    {
                        if (reported.Add(term))
                        {
                            yield return new LintFinding(Id, LintSeverity.Warning, line,
                                $"\"{term.ToLowerInvariant()}\" in {definition.Id} is vague. Say what it means in numbers or behaviour someone can check.");
                        }
                    }
                }
            }
        }

        // The phrases that span more than one word: (first word, the rest straight after it).
        private static readonly (string First, string Tail)[] Phrases =
        [
            ("as", " needed"), ("as", " appropriate"), ("if", " possible"), ("and", "/or"), ("etc", "."),
        ];

        // The vague terms in a line, left to right. A word is a run of letters, digits, '_' and '-', so
        // "fast-paced" isn't "fast" and "user-friendly" is one word. A plain scan, not a regex of
        // every term: it keeps a 2,000-line document well inside NFR-2's 50 ms on slow machines.
        internal static IEnumerable<string> FindTerms(string text)
        {
            var i = 0;
            while (i < text.Length)
            {
                if (!IsWordChar(text[i]))
                {
                    i++;
                    continue;
                }

                var start = i;
                while (i < text.Length && IsWordChar(text[i]))
                {
                    i++;
                }

                var length = i - start;
                if (length <= 3 && PhraseTail(text, start, i) is { } tail)
                {
                    i += tail.Length;
                    yield return text[start..i];
                }
                else if (length is >= 4 and <= LongestTerm && TermLookup.Contains(text.AsSpan(start, length)))
                {
                    yield return text[start..i];
                }
            }
        }

        private const int LongestTerm = 13; // "appropriately", "user-friendly"

        private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> TermLookup =
            Terms.GetAlternateLookup<ReadOnlySpan<char>>();

        // The rest of a phrase whose first word is text[start..end], or null.
        private static string? PhraseTail(string text, int start, int end)
        {
            var word = text.AsSpan(start, end - start);
            foreach (var (first, tail) in Phrases)
            {
                if (word.Equals(first, StringComparison.OrdinalIgnoreCase) && EndsPhrase(text, end, tail))
                {
                    return tail;
                }
            }

            return null;
        }

        // `rest` follows at `at`, and a word doesn't carry on after it (a trailing "." ends "etc.").
        private static bool EndsPhrase(string text, int at, string rest)
        {
            if (string.Compare(text, at, rest, 0, rest.Length, StringComparison.OrdinalIgnoreCase) != 0 || at + rest.Length > text.Length)
            {
                return false;
            }

            var after = at + rest.Length;
            return rest == "." || after == text.Length || !IsWordChar(text[after]);
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';
    }

    // R1.3.4
    private sealed class NoAcceptanceCriteria : ILintRule
    {
        public string Id => "R1.3.4";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            var ids = context.OwnIndex.Ids;
            if (ids.Any(RequirementIndex.IsImplementable) && !ids.Any(i => i.StartsWith("AC-", StringComparison.OrdinalIgnoreCase)))
            {
                yield return new LintFinding(Id, LintSeverity.Warning, 0,
                    "There are no acceptance criteria. Add an \"Acceptance criteria\" section with AC-1, AC-2 … so the spec can be verified.");
            }
        }
    }
}

// specs/spec-closed-loop R1.4: the rules for tasks.md. They need the requirements (R1.4.1, R1.4.3,
// R1.4.4) and stay quiet without them, or when the requirements have no IDs to refer to (NFR-5).
internal static class TasksRules
{
    public static IReadOnlyList<ILintRule> All { get; } =
        [new UnknownReference(), new DuplicateTaskId(), new NoReference(), new Uncovered()];

    private static bool HasIds(LintContext context) => context.Requirements is { Ids.Count: > 0 };

    private static TraceabilityReport Report(LintContext context) =>
        TraceabilityReport.Build(context.Requirements!, context.Document);

    private static string Name(SpecItem task) =>
        TaskIdAssigner.LeadingId(task.Title) ?? $"\"{SpecLintText.Shorten(task.Title)}\"";

    // R1.4.1
    private sealed class UnknownReference : ILintRule
    {
        public string Id => "R1.4.1";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            if (!HasIds(context))
            {
                yield break;
            }

            foreach (var (reference, task) in Report(context).UnknownReferences)
            {
                yield return new LintFinding(Id, LintSeverity.Error, task.SourceLine + 1,
                    $"{Name(task)} refers to {reference}, which requirements.md doesn't define.");
            }
        }
    }

    // R1.4.2. Only IDs written in the task count: TaskIdAssigner's #n IDs are unique by construction.
    private sealed class DuplicateTaskId : ILintRule
    {
        public string Id => "R1.4.2";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var task in TaskIdAssigner.LeafTasks(context.Document))
            {
                if (TaskIdAssigner.LeadingId(task.Title) is { } id && !first.TryAdd(id, task.SourceLine + 1))
                {
                    yield return new LintFinding(Id, LintSeverity.Error, task.SourceLine + 1,
                        $"{id} is already used on line {first[id]}. Give this task a new ID.");
                }
            }
        }
    }

    // R1.4.3
    private sealed class NoReference : ILintRule
    {
        public string Id => "R1.4.3";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            if (!HasIds(context))
            {
                yield break;
            }

            foreach (var task in TaskIdAssigner.LeafTasks(context.Document))
            {
                if (TraceabilityReport.ExtractReferences(task).Count == 0)
                {
                    yield return new LintFinding(Id, LintSeverity.Warning, task.SourceLine + 1,
                        $"{Name(task)} doesn't say which requirement it's for. End it with the IDs, like _(R1.2)_.");
                }
            }
        }
    }

    // R1.4.4. About requirements.md but shown here, where the fix (a task) goes, so it has no line.
    private sealed class Uncovered : ILintRule
    {
        public string Id => "R1.4.4";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            if (!HasIds(context))
            {
                yield break;
            }

            foreach (var id in Report(context).Uncovered)
            {
                yield return new LintFinding(Id, LintSeverity.Warning, 0,
                    $"No task covers {id}. Add one, or say why it needs none.");
            }
        }
    }
}

// specs/spec-closed-loop R1.5
internal static class DesignRules
{
    public static IReadOnlyList<ILintRule> All { get; } = [Placeholders.Instance];
}

// R1.3.5 (and R1.5 for design.md): text that was meant to be replaced. HTML comments are the
// templates' guidance, not leftovers, so they're skipped along with code.
internal sealed partial class Placeholders : ILintRule
{
    public static Placeholders Instance { get; } = new();

    public string Id => "R1.3.5";

    public IEnumerable<LintFinding> Run(LintContext context)
    {
        foreach (var (line, text) in SpecLintText.ProseLines(context.Lines))
        {
            if (text.Contains(SpecTemplates.SampleRequirementText, StringComparison.Ordinal) ||
                text.Contains("— " + SpecTemplates.SampleRequirementTitle, StringComparison.Ordinal))
            {
                yield return new LintFinding(Id, LintSeverity.Warning, line,
                    "This is the template's sample text. Replace it with a real requirement.");
                continue;
            }

            if (MarkerPattern().Match(SpecLintText.WithoutQuotesAndCode(text)) is { Success: true } marker)
            {
                yield return new LintFinding(Id, LintSeverity.Warning, line,
                    $"\"{marker.Value}\" marks something left to decide. Settle it before approving.");
            }
        }
    }

    // Upper case only, so "a todo list" isn't flagged.
    [GeneratedRegex(@"(?<![\w])(?:TBD|TODO)(?![\w])|\?{3,}")]
    private static partial Regex MarkerPattern();
}

internal static partial class SpecLintText
{
    // The 1-based lines outside code fences, with HTML comments removed (a comment's own lines are
    // returned empty, so line numbers stay right).
    public static IEnumerable<(int Line, string Text)> ProseLines(IReadOnlyList<string> lines)
    {
        string? fence = null;
        var inComment = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var fenceMatch = FencePattern().Match(line);
            if (fenceMatch.Success && !inComment)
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

            var text = new System.Text.StringBuilder();
            var rest = line;
            while (rest.Length > 0)
            {
                if (inComment)
                {
                    var end = rest.IndexOf("-->", StringComparison.Ordinal);
                    if (end < 0)
                    {
                        rest = string.Empty;
                        break;
                    }

                    inComment = false;
                    rest = rest[(end + 3)..];
                }
                else
                {
                    var start = rest.IndexOf("<!--", StringComparison.Ordinal);
                    if (start < 0)
                    {
                        text.Append(rest);
                        break;
                    }

                    text.Append(rest[..start]);
                    inComment = true;
                    rest = rest[(start + 4)..];
                }
            }

            yield return (i + 1, text.ToString());
        }
    }

    // The 1-based lines that wrap a definition's text: indented or plain text straight after it, up
    // to a blank line, a heading, a list item or a fence.
    public static IEnumerable<int> Continuation(IReadOnlyList<string> lines, int definitionLine)
    {
        for (var i = definitionLine; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || BlockStartPattern().IsMatch(line))
            {
                yield break;
            }

            yield return i + 1;
        }
    }

    public static bool HasChildren(RequirementIndex index, string id) => index.HasDefinedChildren(id);

    // Inline code, "quoted" and “quoted” text, and HTML comments are mentions, not uses.
    public static string WithoutQuotesAndCode(string line) =>
        line.AsSpan().IndexOfAny("`\"“<") < 0 ? line : QuotedPattern().Replace(line, " ");

    public static string Shorten(string title)
    {
        var trimmed = title.Trim();
        return trimmed.Length <= 40 ? trimmed : trimmed[..39] + "…";
    }

    [GeneratedRegex(@"^\s{0,3}(`{3,}|~{3,})")]
    private static partial Regex FencePattern();

    [GeneratedRegex(@"^\s*(?:#{1,6}\s|[-*+]\s|\d+[.)]\s|`{3,}|~{3,}|\|)")]
    private static partial Regex BlockStartPattern();

    [GeneratedRegex(@"`[^`]*`|""[^""]*""|“[^”]*”|<!--.*?-->")]
    private static partial Regex QuotedPattern();
}

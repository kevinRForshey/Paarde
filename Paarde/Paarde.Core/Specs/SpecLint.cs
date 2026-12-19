using System.Text.RegularExpressions;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

public enum LintSeverity
{
    Warning,
    Error,
}

// specs/spec-closed-loop R1.2: one problem in a spec document. Line is 1-based; 0 means the
// finding is about the document as a whole (R1.3.4) and has nowhere to jump to.
public sealed record LintFinding(string RuleId, LintSeverity Severity, int Line, string Message);

public sealed record LintResult(IReadOnlyList<LintFinding> Findings, int IgnoredCount)
{
    public static LintResult Empty { get; } = new([], 0);

    public int ErrorCount { get; } = Findings.Count(f => f.Severity == LintSeverity.Error);

    public int WarningCount { get; } = Findings.Count(f => f.Severity == LintSeverity.Warning);

    public bool HasErrors => ErrorCount > 0;
}

// What a rule sees. Parsed views are built on first use, so a rule that only reads lines costs
// nothing extra.
public sealed class LintContext
{
    private readonly Lazy<RequirementIndex> _ownIndex;
    private readonly Lazy<SpecDocument> _document;

    public LintContext(SpecPhase phase, string text, RequirementIndex? requirements = null)
    {
        Phase = phase;
        Text = text;
        Lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        Requirements = requirements;
        _ownIndex = new Lazy<RequirementIndex>(() => RequirementIndex.Parse(text));
        _document = new Lazy<SpecDocument>(() => SpecParser.Parse(text));
    }

    public SpecPhase Phase { get; }

    public string Text { get; }

    // The document's lines without line endings; Lines[0] is line 1.
    public IReadOnlyList<string> Lines { get; }

    // The spec's requirements, for rules on other documents (R1.4). Null when there's no
    // requirements document, and those rules then stay quiet.
    public RequirementIndex? Requirements { get; }

    // This document parsed as requirements (R1.3).
    public RequirementIndex OwnIndex => _ownIndex.Value;

    // This document parsed as a task list (R1.4).
    public SpecDocument Document => _document.Value;
}

public interface ILintRule
{
    string Id { get; }

    IEnumerable<LintFinding> Run(LintContext context);
}

// specs/spec-closed-loop R1: the deterministic, offline quality check for a phase document.
public static partial class SpecLint
{
    public static LintResult Check(SpecPhase phase, string text, RequirementIndex? requirements = null) =>
        Check(new LintContext(phase, text, requirements), RulesFor(phase));

    public static IReadOnlyList<ILintRule> RulesFor(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => RequirementsRules.All,
        SpecPhase.Tasks => TasksRules.All,
        _ => DesignRules.All,
    };

    internal static LintResult Check(LintContext context, IReadOnlyList<ILintRule> rules)
    {
        if (string.IsNullOrWhiteSpace(context.Text))
        {
            return LintResult.Empty;
        }

        var ignores = IgnoresByLine(context.Lines);
        var kept = new List<LintFinding>();
        var ignored = 0;
        foreach (var finding in rules.SelectMany(r => r.Run(context)))
        {
            if (IsIgnored(finding, ignores))
            {
                ignored++;
            }
            else
            {
                kept.Add(finding);
            }
        }

        kept.Sort((a, b) => a.Line != b.Line
            ? a.Line.CompareTo(b.Line)
            : string.CompareOrdinal(a.RuleId, b.RuleId));
        return new LintResult(kept, ignored);
    }

    // R1.7: a finding is ignored when its rule is named in a paarde-ignore comment on its own line
    // or the line above. Document-level findings (line 0) can't be ignored this way.
    private static bool IsIgnored(LintFinding finding, IReadOnlyDictionary<int, HashSet<string>> ignores) =>
        finding.Line > 0 &&
        ((ignores.TryGetValue(finding.Line, out var same) && same.Contains(finding.RuleId)) ||
         (ignores.TryGetValue(finding.Line - 1, out var above) && above.Contains(finding.RuleId)));

    internal static IReadOnlyDictionary<int, HashSet<string>> IgnoresByLine(IReadOnlyList<string> lines)
    {
        var result = new Dictionary<int, HashSet<string>>();
        for (var i = 0; i < lines.Count; i++)
        {
            foreach (Match match in IgnorePattern().Matches(lines[i]))
            {
                var ids = match.Groups["ids"].Value
                    .Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (!result.TryGetValue(i + 1, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    result[i + 1] = set;
                }

                set.UnionWith(ids);
            }
        }

        return result;
    }

    [GeneratedRegex(@"<!--\s*paarde-ignore:\s*(?<ids>[^>]*?)\s*-->", RegexOptions.IgnoreCase)]
    private static partial Regex IgnorePattern();
}

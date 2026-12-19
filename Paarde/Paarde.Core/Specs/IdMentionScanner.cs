using System.Text.RegularExpressions;

namespace Paarde.Core.Specs;

// One place a spec ID is named in the project: a 1-based line in a file, relative to the project root
// with '/' separators.
public sealed record IdMention(string Id, string Path, int Line, bool IsTest);

// specs/spec-closed-loop R2.3, R2.4: finds a spec's requirement and task IDs in one source file. Pure;
// the project walk lives in IdMentionIndex. Build one scanner per ID set with For and reuse it for
// every file, so the ID regex is built once.
public sealed partial class IdMentionScanner
{
    private readonly IReadOnlyDictionary<string, string> _aliases;
    private readonly Regex _ids;
    private readonly Regex? _aliasIds;
    private readonly string _feature;

    private IdMentionScanner(IReadOnlySet<string> ids, string specFolderName)
    {
        _feature = specFolderName;

        // Longest first, so R1.2 wins over R1 where both could start a match.
        var ordered = ids.Where(i => i.Length > 0).OrderByDescending(i => i.Length).ThenBy(i => i, StringComparer.Ordinal).ToList();
        _ids = ordered.Count == 0
            ? NeverPattern()
            : new Regex(@"(?<![\w.-])(?:" + string.Join("|", ordered.Select(Regex.Escape)) + @")(?![\w-]|\.\d)",
                RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // AC-5: test names can't hold dots, so R1_2 stands for R1.2 in test files. A test name goes on
        // after the ID ("R1_2_RejectsEmpty"), so only a letter or digit straight after it, or "_<digit>"
        // (a deeper ID such as R1_2_3), ends the match.
        _aliases = ordered.Where(i => IdentifierSafe().IsMatch(i))
            .ToDictionary(i => i.Replace('.', '_'), i => i, StringComparer.Ordinal);
        _aliasIds = _aliases.Count == 0
            ? null
            : new Regex(@"(?<![A-Za-z0-9])(?:" + string.Join("|", _aliases.Keys.OrderByDescending(a => a.Length).Select(Regex.Escape)) +
                        @")(?![A-Za-z0-9]|_\d)", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    public static IdMentionScanner For(IReadOnlySet<string> ids, string specFolderName) => new(ids, specFolderName);

    // Convenience for a single file; builds the scanner each call.
    public static IEnumerable<IdMention> Scan(string relativePath, string text, IReadOnlySet<string> ids, string specFolderName) =>
        For(ids, specFolderName).Scan(relativePath, text);

    // Each ID at most once per line, in line order.
    public IReadOnlyList<IdMention> Scan(string relativePath, string text)
    {
        var path = relativePath.Replace('\\', '/');
        var isTest = IsTestPath(path);
        var lineStarts = LineStarts(text);
        var quoted = SpanMask.For(path, text);
        var seen = new HashSet<(string, int)>();
        var found = new List<(int Index, IdMention Mention)>();

        void Add(string id, int index)
        {
            var line = LineOf(lineStarts, index);
            if (seen.Add((id, line)))
            {
                found.Add((index, new IdMention(id, path, line, isTest)));
            }
        }

        foreach (Match match in _ids.Matches(text))
        {
            var qualifier = QualifierOf(text, lineStarts, match.Index);
            if (qualifier == Qualifier.OtherSpec)
            {
                continue;
            }

            // R2.4: a bare ID counts in a comment or string; one qualified by this spec's folder
            // counts anywhere.
            if (qualifier == Qualifier.ThisSpec || quoted.Covers(match.Index))
            {
                Add(match.Value, match.Index);
            }
        }

        if (isTest && _aliasIds is { } aliasIds)
        {
            foreach (Match match in aliasIds.Matches(text))
            {
                if (QualifierOf(text, lineStarts, match.Index) != Qualifier.OtherSpec)
                {
                    Add(_aliases[match.Value], match.Index);
                }
            }
        }

        return found.OrderBy(f => f.Index).Select(f => f.Mention).ToList();
    }

    // R2.3: a `*.Tests` (or `*.Test`) project, a test/tests/__tests__ folder, or a test-named file.
    public static bool IsTestPath(string relativePath)
    {
        var segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return false;
        }

        foreach (var folder in segments[..^1])
        {
            if (folder.Equals("test", StringComparison.OrdinalIgnoreCase) ||
                folder.Equals("tests", StringComparison.OrdinalIgnoreCase) ||
                folder.Equals("__tests__", StringComparison.OrdinalIgnoreCase) ||
                folder.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase) ||
                folder.EndsWith(".Test", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return TestFileName().IsMatch(segments[^1]);
    }

    private enum Qualifier
    {
        None,
        ThisSpec,
        OtherSpec,
    }

    // A line that names a spec folder ("specs/sdd-workflow R6.1") ties the IDs on it to that spec.
    private Qualifier QualifierOf(string text, List<int> lineStarts, int index)
    {
        var line = LineOf(lineStarts, index);
        var start = lineStarts[line - 1];
        var end = line < lineStarts.Count ? lineStarts[line] : text.Length;
        var result = Qualifier.None;
        foreach (Match match in SpecFolderPattern().Matches(text[start..end]))
        {
            if (match.Groups["name"].Value.Equals(_feature, StringComparison.OrdinalIgnoreCase))
            {
                return Qualifier.ThisSpec;
            }

            result = Qualifier.OtherSpec;
        }

        return result;
    }

    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            starts.Add(i + 1);
        }

        return starts;
    }

    private static int LineOf(List<int> lineStarts, int index)
    {
        var found = lineStarts.BinarySearch(index);
        return found >= 0 ? found + 1 : ~found;
    }

    [GeneratedRegex("(?!)")]
    private static partial Regex NeverPattern();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.]*$")]
    private static partial Regex IdentifierSafe();

    [GeneratedRegex(@"specs/(?<name>[A-Za-z0-9][\w.-]*)")]
    private static partial Regex SpecFolderPattern();

    // FooTest.cs, FooTests.java, foo.test.ts, foo.spec.js, foo_test.go, test_foo.py.
    [GeneratedRegex(@"(?:Tests?\.[^.]+$|\.(?:test|spec)\.[^.]+$|_test\.[^.]+$|^test_.+\.py$)")]
    private static partial Regex TestFileName();
}

// R2.4: which characters of a file are inside a comment or a string literal. A light lexer chosen by
// extension; it needn't be exact, because a false positive only shows one extra mention. Files of an
// unknown kind (and prose: Markdown, text) count everywhere.
internal sealed class SpanMask
{
    private readonly bool[]? _covered;

    private SpanMask(bool[]? covered) => _covered = covered;

    public bool Covers(int index) => _covered is null || _covered[index];

    private enum Syntax
    {
        Everywhere,
        CLike,
        Hash,
        DashDash,
        Markup,
    }

    public static SpanMask For(string path, string text)
    {
        var syntax = SyntaxOf(Path.GetExtension(path).ToLowerInvariant());
        return syntax == Syntax.Everywhere ? new SpanMask(null) : new SpanMask(Lex(text, syntax));
    }

    private static Syntax SyntaxOf(string extension) => extension switch
    {
        ".cs" or ".csx" or ".java" or ".kt" or ".kts" or ".scala" or ".js" or ".jsx" or ".mjs" or ".cjs" or ".ts" or ".tsx" or ".go"
            or ".rs" or ".c" or ".h" or ".cc" or ".cpp" or ".hpp" or ".swift" or ".dart" or ".php" or ".fs" or ".css" or ".scss"
            or ".less" or ".groovy" or ".gradle" => Syntax.CLike,
        ".py" or ".rb" or ".sh" or ".bash" or ".zsh" or ".ps1" or ".psm1" or ".yml" or ".yaml" or ".toml" or ".r" or ".pl"
            or ".cmake" or ".tf" or ".ini" or ".cfg" => Syntax.Hash,
        ".sql" or ".lua" or ".hs" => Syntax.DashDash,
        ".xml" or ".html" or ".htm" or ".axaml" or ".xaml" or ".csproj" or ".fsproj" or ".props" or ".targets" or ".svg"
            or ".vue" or ".razor" or ".cshtml" or ".resx" => Syntax.Markup,
        _ => Syntax.Everywhere,
    };

    private static bool[] Lex(string text, Syntax syntax)
    {
        var covered = new bool[text.Length];
        var i = 0;

        void Mark(int from, int to)
        {
            Array.Fill(covered, true, from, Math.Min(to, text.Length) - from);
        }

        int EndOfLine(int from)
        {
            var end = text.IndexOf('\n', from);
            return end < 0 ? text.Length : end;
        }

        int EndOf(string close, int from)
        {
            var end = text.IndexOf(close, from, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + close.Length;
        }

        // A quoted string from `i`; backslash escapes unless verbatim, and it ends at the line's end
        // when unclosed (except a verbatim or backtick string, which may span lines).
        int EndOfString(int from, char quote, bool verbatim)
        {
            var j = from + 1;
            while (j < text.Length)
            {
                var c = text[j];
                if (c == '\\' && !verbatim)
                {
                    j += 2;
                    continue;
                }

                if (c == quote)
                {
                    if (verbatim && j + 1 < text.Length && text[j + 1] == quote)
                    {
                        j += 2;
                        continue;
                    }

                    return j + 1;
                }

                if (c == '\n' && !verbatim && quote != '`')
                {
                    return j;
                }

                j++;
            }

            return text.Length;
        }

        while (i < text.Length)
        {
            var c = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            var end = -1;
            switch (syntax)
            {
                case Syntax.CLike when c == '/' && next == '/':
                    end = EndOfLine(i);
                    break;
                case Syntax.CLike when c == '/' && next == '*':
                    end = EndOf("*/", i + 2);
                    break;
                case Syntax.Hash when c == '#':
                case Syntax.DashDash when c == '-' && next == '-':
                    end = EndOfLine(i);
                    break;
                case Syntax.Markup when c == '<' && string.CompareOrdinal(text, i, "<!--", 0, 4) == 0:
                    end = EndOf("-->", i + 4);
                    break;
            }

            if (end < 0 && (c == '"' || c == '\'' || (c == '`' && syntax == Syntax.CLike)))
            {
                // C#'s @"…" and Python's triple quotes are close enough to "verbatim".
                var verbatim = c == '"' && i > 0 && text[i - 1] == '@' ||
                               syntax == Syntax.Hash && string.CompareOrdinal(text, i, new string(c, 3), 0, 3) == 0;
                end = verbatim && syntax == Syntax.Hash ? EndOf(new string(c, 3), i + 3) : EndOfString(i, c, verbatim);
            }

            if (end > i)
            {
                Mark(i, end);
                i = end;
            }
            else
            {
                i++;
            }
        }

        return covered;
    }
}

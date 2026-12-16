using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Paarde.Core.Helpers;

// Minimal .gitignore matcher, used by ProtectedPathChecker and FileTreeBuilder -
// reads a single top-level `.gitignore` from the project's working directory and matches a
// relative file path against it. Deliberately scoped to the common subset real-world .gitignore
// files actually use: comments ('#'), blank lines, '!' negation (later lines override earlier
// ones, same precedence as git), a leading '/' anchoring a pattern to the root, a trailing '/'
// marking a directory pattern, '*'/'**'/'?' wildcards, and '[...]' character classes (needed for
// this very repo's own .gitignore, which uses '[Bb]in/'-style case-insensitive patterns). Does NOT
// support nested per-directory .gitignore files, a global/user-level gitignore, or
// `.git/info/exclude` - git's full ignore semantics are considerably larger than either consumer
// needs, and this covers every pattern shape in a typical generated .gitignore (Visual Studio's,
// dotnet's, etc.).
public static class GitIgnoreMatcher
{
    // A tree build checks every file in the project, and each check used to re-read .gitignore and
    // build a new Regex per pattern line: with a ~400-line Visual Studio .gitignore that froze the
    // UI for seconds whenever the Project tool window rebuilt its tree. The parsed rules are now
    // cached per .gitignore and only re-read when its size or write time changes.
    private static readonly ConcurrentDictionary<string, GitIgnoreRules> Cache = new(StringComparer.Ordinal);

    public static bool IsIgnored(string workingDirectoryPath, string relativeFilePath) =>
        Load(workingDirectoryPath).IsIgnored(relativeFilePath);

    // The rules of the working directory's top-level .gitignore (none when it's missing or can't
    // be read).
    public static GitIgnoreRules Load(string workingDirectoryPath)
    {
        var gitIgnorePath = Path.Combine(workingDirectoryPath, ".gitignore");
        FileInfo file;
        try
        {
            file = new FileInfo(gitIgnorePath);
            if (!file.Exists)
            {
                Cache.TryRemove(gitIgnorePath, out _);
                return GitIgnoreRules.Empty;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return GitIgnoreRules.Empty;
        }

        if (Cache.TryGetValue(gitIgnorePath, out var cached) && cached.IsFor(file.Length, file.LastWriteTimeUtc))
        {
            return cached;
        }

        string[] lines;
        try
        {
            lines = File.ReadAllLines(gitIgnorePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return GitIgnoreRules.Empty;
        }

        var rules = new GitIgnoreRules(ParseRules(lines), file.Length, file.LastWriteTimeUtc);
        Cache[gitIgnorePath] = rules;
        return rules;
    }

    private static List<GitIgnoreRule> ParseRules(string[] lines)
    {
        var rules = new List<GitIgnoreRule>();
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();

            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var negate = line.StartsWith('!');
            if (negate)
            {
                line = line[1..];
            }

            if (line.Length == 0)
            {
                continue;
            }

            var anchoredToRoot = line.StartsWith('/');
            if (anchoredToRoot)
            {
                line = line[1..];
            }

            // A trailing '/' just marks "this is meant to be a directory" - stripped before building
            // the regex. It doesn't change matching here: git recursively ignores everything under a
            // matched directory regardless of whether the pattern that matched it had a trailing
            // slash, so every pattern already gets that treatment (checked against every ancestor
            // prefix of the path, not just the full path - see GitIgnoreRules.IsIgnored).
            line = line.TrimEnd('/');

            // An unanchored pattern with no '/' (most of them: "*.user", "[Bb]in") can only match
            // one whole path segment, so it's matched against segment names with a "^...$" regex,
            // which rejects most names on their first character, instead of "(^|.*/)...$" against
            // every prefix. "**" can span segments, so it keeps the general form.
            var matchesSegment = !anchoredToRoot && !line.Contains('/') && !line.Contains("**", StringComparison.Ordinal);
            rules.Add(new GitIgnoreRule(BuildRegex(line, anchoredToRoot || matchesSegment), negate, matchesSegment));
        }

        return rules;
    }

    private static Regex BuildRegex(string pattern, bool anchored)
    {
        var regexText = new StringBuilder();

        // Anchored: must match from the very start of the text (the path, or one segment of it).
        // Unanchored: matches starting at any path component, not just the root - "bin" should
        // also catch "src/bin".
        regexText.Append(anchored ? "^" : "(^|.*/)");

        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];

            if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                regexText.Append(".*");
                i++;
            }
            else if (c == '*')
            {
                regexText.Append("[^/]*");
            }
            else if (c == '?')
            {
                regexText.Append("[^/]");
            }
            else if (c == '[')
            {
                var closingBracket = pattern.IndexOf(']', i + 1);
                if (closingBracket < 0)
                {
                    regexText.Append(Regex.Escape(c.ToString()));
                }
                else
                {
                    // Passed through as-is (minus the brackets themselves) rather than escaped - a
                    // gitignore character class like "[Dd]" or "[a-z]" already matches regex's own
                    // '[...]' syntax.
                    regexText.Append('[').Append(pattern.AsSpan(i + 1, closingBracket - i - 1)).Append(']');
                    i = closingBracket;
                }
            }
            else
            {
                regexText.Append(Regex.Escape(c.ToString()));
            }
        }

        regexText.Append('$');
        return new Regex(regexText.ToString(), RegexOptions.CultureInvariant);
    }
}

internal sealed record GitIgnoreRule(Regex Pattern, bool Negate, bool MatchesSegment);

// One .gitignore's parsed patterns. Thread-safe (Regex matching is), so a tree can be built off
// the UI thread.
public sealed class GitIgnoreRules
{
    public static readonly GitIgnoreRules Empty = new([], -1, default);

    private readonly IReadOnlyList<GitIgnoreRule> _rules;
    private readonly long _length;
    private readonly DateTime _lastWriteUtc;

    internal GitIgnoreRules(IReadOnlyList<GitIgnoreRule> rules, long length, DateTime lastWriteUtc)
    {
        _rules = rules;
        _length = length;
        _lastWriteUtc = lastWriteUtc;
    }

    internal bool IsFor(long length, DateTime lastWriteUtc) => _length == length && _lastWriteUtc == lastWriteUtc;

    public bool IsIgnored(string relativeFilePath)
    {
        if (_rules.Count == 0)
        {
            return false;
        }

        var normalizedPath = relativeFilePath.Replace('\\', '/').TrimStart('/');

        // Every ancestor prefix ("a", "a/b", "a/b/c.txt"), so a pattern naming a directory also
        // ignores everything under it; and the segments ("a", "b", "c.txt") for single-segment
        // patterns, which is the same test (see ParseRules).
        var prefixes = new List<string>();
        for (var slash = normalizedPath.IndexOf('/'); slash >= 0; slash = normalizedPath.IndexOf('/', slash + 1))
        {
            prefixes.Add(normalizedPath[..slash]);
        }

        prefixes.Add(normalizedPath);
        var segments = normalizedPath.Split('/');

        // Later lines win over earlier ones regardless of direction (ignore then un-ignore, or
        // vice versa) - matches git's own last-match-wins precedence.
        var ignored = false;
        foreach (var rule in _rules)
        {
            if (rule.Negate == ignored && (rule.MatchesSegment ? Array.Exists(segments, rule.Pattern.IsMatch) : prefixes.Exists(rule.Pattern.IsMatch)))
            {
                ignored = !rule.Negate;
            }
        }

        return ignored;
    }
}

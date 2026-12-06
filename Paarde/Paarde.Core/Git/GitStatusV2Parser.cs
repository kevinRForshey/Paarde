using System.Globalization;

namespace Paarde.Core.Git;

// Parses `git status --porcelain=v2 --branch -z --untracked-files=all`. Entries are NUL-terminated;
// a rename/copy ("2") entry is followed by one more NUL-terminated field, the original path.
public static class GitStatusV2Parser
{
    public static GitRepositoryState Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        string? branch = null;
        var detached = false;
        var hasCommits = true;
        string? upstream = null;
        int ahead = 0, behind = 0;
        var changes = new List<GitChange>();

        var fields = output.Split('\0');
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            if (field.Length == 0)
            {
                continue;
            }

            if (field.StartsWith("# ", StringComparison.Ordinal))
            {
                ParseHeader(field, ref branch, ref detached, ref hasCommits, ref upstream, ref ahead, ref behind);
                continue;
            }

            switch (field[0])
            {
                case '1':
                {
                    // 1 XY sub mH mI mW hH hI path
                    var parts = field.Split(' ', 9);
                    if (parts.Length == 9)
                    {
                        changes.Add(new GitChange(parts[8], parts[1][0], parts[1][1]));
                    }

                    break;
                }

                case '2':
                {
                    // 2 XY sub mH mI mW hH hI Xscore path \0 origPath
                    var parts = field.Split(' ', 10);
                    var original = i + 1 < fields.Length ? fields[++i] : null;
                    if (parts.Length == 10)
                    {
                        changes.Add(new GitChange(parts[9], parts[1][0], parts[1][1], original));
                    }

                    break;
                }

                case 'u':
                {
                    // u XY sub m1 m2 m3 mW h1 h2 h3 path
                    var parts = field.Split(' ', 11);
                    if (parts.Length == 11)
                    {
                        changes.Add(new GitChange(parts[10], parts[1][0], parts[1][1], IsConflicted: true));
                    }

                    break;
                }

                case '?':
                    if (field.Length > 2)
                    {
                        changes.Add(new GitChange(field[2..], '?', '?'));
                    }

                    break;
            }
        }

        return new GitRepositoryState(true, branch, detached, hasCommits, upstream, ahead, behind, changes);
    }

    private static void ParseHeader(string field, ref string? branch, ref bool detached, ref bool hasCommits,
        ref string? upstream, ref int ahead, ref int behind)
    {
        var parts = field.Split(' ');
        if (parts.Length < 3)
        {
            return;
        }

        switch (parts[1])
        {
            case "branch.oid":
                hasCommits = parts[2] != "(initial)";
                break;
            case "branch.head":
                detached = parts[2] == "(detached)";
                branch = detached ? null : parts[2];
                break;
            case "branch.upstream":
                upstream = parts[2];
                break;
            case "branch.ab" when parts.Length >= 4:
                int.TryParse(parts[2].TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out ahead);
                int.TryParse(parts[3].TrimStart('-'), NumberStyles.Integer, CultureInfo.InvariantCulture, out behind);
                break;
        }
    }
}

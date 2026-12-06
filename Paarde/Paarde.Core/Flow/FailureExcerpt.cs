using System.Text;

namespace Paarde.Core.Flow;

// R5.1: the part of a failed check's output worth showing (and sending to the agent): error-looking
// lines from anywhere plus the tail, deduplicated, in original order, capped at 8 KB.
public static class FailureExcerpt
{
    public const int TailLineCount = 40;
    public const int MaxBytes = 8 * 1024;

    private static readonly string[] Keywords = ["error", "fail", "exception", "panic", "assert"];

    public static string Build(string? standardOutput, string? standardError)
    {
        var combined = string.Join('\n', new[] { standardOutput, standardError }.Where(s => !string.IsNullOrEmpty(s)));
        if (combined.Length == 0)
        {
            return string.Empty;
        }

        var lines = combined.Replace("\r\n", "\n").Split('\n');
        var keep = new SortedSet<int>();

        for (var i = 0; i < lines.Length; i++)
        {
            if (Keywords.Any(k => lines[i].Contains(k, StringComparison.OrdinalIgnoreCase)))
            {
                keep.Add(i);
            }
        }

        for (var i = Math.Max(0, lines.Length - TailLineCount); i < lines.Length; i++)
        {
            keep.Add(i);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var selected = keep
            .Select(i => lines[i].TrimEnd())
            .Where(l => l.Length > 0 && seen.Add(l))
            .ToList();

        // Over the cap: drop from the front, so the lines closest to the failure survive.
        var kept = new List<string>();
        var bytes = 0;
        for (var i = selected.Count - 1; i >= 0; i--)
        {
            var size = Encoding.UTF8.GetByteCount(selected[i]) + 1;
            if (bytes + size > MaxBytes)
            {
                break;
            }

            bytes += size;
            kept.Add(selected[i]);
        }

        kept.Reverse();
        return string.Join('\n', kept);
    }
}

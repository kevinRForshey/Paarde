using System.Text;

namespace Paarde.Core.Specs;

// A file the verify prompt wants, with the 1-based lines that matter most (its ID mentions); the
// caller reads it from disk.
public sealed record VerifyFileRequest(string Path, IReadOnlyList<int> FocusLines);

// A requested file's content, as read.
public sealed record VerifyFile(string Path, string Content, IReadOnlyList<int> FocusLines);

// specs/spec-closed-loop R4.4: the "Ask the agent to verify" prompt. Follows ReviewQuestionPrompt: one
// prompt under the same 60 KB cap, with whole files first and, once they no longer fit, only the
// lines around each file's mentions. Pure; the view model reads the files.
public static class VerifyPrompt
{
    public const int MaxPromptChars = 60_000;

    public const int ContextLines = 20;

    public const string ResourceName = "Paarde.Core.Prompts.VerifySpecV1.txt";

    private static readonly Lazy<string> Instructions = new(() =>
    {
        using var stream = typeof(VerifyPrompt).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded prompt '{ResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    });

    public static string InstructionText => Instructions.Value;

    // The files worth showing for these items, most useful first: those their tasks changed (most
    // recently changed first), then code that mentions them, then tests. Paths are distinct.
    public static IReadOnlyList<VerifyFileRequest> FilesFor(IReadOnlyList<VerificationItem> items, SpecTrace trace, IReadOnlyList<IdMention> mentions)
    {
        var ids = new HashSet<string>(items.Select(i => i.Id), StringComparer.OrdinalIgnoreCase);
        var rows = trace.Rows.Where(r => ids.Contains(r.Id)).ToList();
        var related = mentions
            .Where(m => ids.Any(id => RequirementIndex.AreRelated(m.Id, id)) ||
                        rows.Any(r => r.Mentions.Contains(m)))
            .ToList();
        var focus = related.GroupBy(m => m.Path, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<int>)[.. g.Select(m => m.Line).Distinct().Order()], StringComparer.Ordinal);

        var order = rows.SelectMany(r => r.Files)
            .OrderByDescending(f => f.LastAt)
            .ThenBy(f => f.Path, StringComparer.Ordinal)
            .Select(f => f.Path)
            .Concat(related.Where(m => !m.IsTest).Select(m => m.Path).Order(StringComparer.Ordinal))
            .Concat(related.Where(m => m.IsTest).Select(m => m.Path).Order(StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal);

        return [.. order.Select(p => new VerifyFileRequest(p, focus.GetValueOrDefault(p) ?? []))];
    }

    public static string Build(string specName, IReadOnlyList<VerificationItem> items, SpecTrace trace, IReadOnlyList<VerifyFile> files)
    {
        var sb = new StringBuilder(InstructionText.TrimEnd()).Append('\n');
        sb.Append("\n# Spec: ").Append(specName).Append('\n');
        sb.Append("\n## Items to verify\n\n");
        var rows = trace.Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            sb.Append("- ").Append(item.Id).Append(": ").Append(item.Text).Append('\n');
            if (rows.TryGetValue(item.Id, out var row))
            {
                if (row.Tasks.Count > 0)
                {
                    sb.Append("  - Tasks: ").Append(string.Join("; ", row.Tasks.Select(t => $"{t.Id} {t.Title}{(t.IsDone ? " (done)" : string.Empty)}"))).Append('\n');
                }

                if (row.Files.Count > 0)
                {
                    sb.Append("  - Files changed: ").Append(string.Join(", ", row.Files.Select(f => f.Path))).Append('\n');
                }

                if (row.Mentions.Count > 0)
                {
                    sb.Append("  - Mentioned at: ").Append(string.Join(", ", row.Mentions.Select(m => $"{m.Path}:{m.Line}").Distinct())).Append('\n');
                }
            }
        }

        sb.Append("\n## Files\n");
        var left = new List<string>();
        foreach (var file in files)
        {
            var budget = MaxPromptChars - sb.Length;
            var section = Section(file, full: true);
            if (section.Length > budget && file.FocusLines.Count > 0)
            {
                section = Section(file, full: false);
            }

            if (section.Length > budget)
            {
                left.Add(file.Path);
                continue;
            }

            sb.Append(section);
        }

        if (left.Count > 0)
        {
            // The agent should know what it can't see, so it answers "unsure" rather than "not met".
            var note = "\n(Left out to keep the prompt short: " + string.Join(", ", left) + ")\n";
            if (sb.Length + note.Length <= MaxPromptChars)
            {
                sb.Append(note);
            }
        }

        return sb.ToString();
    }

    private static string Section(VerifyFile file, bool full)
    {
        var sb = new StringBuilder();
        var lines = file.Content.ReplaceLineEndings("\n").Split('\n');
        sb.Append("\n### File: ").Append(file.Path).Append(full ? "\n```\n" : " (lines around the mentions)\n```\n");
        HashSet<int>? keep = full ? null : [.. file.FocusLines.SelectMany(l => Enumerable.Range(l - ContextLines, 2 * ContextLines + 1))];
        var skipped = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (keep is not null && !keep.Contains(i + 1))
            {
                if (!skipped)
                {
                    sb.Append("…\n");
                    skipped = true;
                }

                continue;
            }

            skipped = false;
            sb.Append(i + 1).Append(": ").Append(lines[i]).Append('\n');
        }

        sb.Append("```\n");
        return sb.ToString();
    }
}

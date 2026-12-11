using System.Text;
using Paarde.Core.Models;

namespace Paarde.Core.Review;

// specs/enforced-code-review R3.2, NFR-5: the prompt that asks for a question pool per file. Files
// are batched so each prompt stays under the same 60 KB cap as SpecPrompts; a file too big for a
// batch on its own is cut down to its changes with 20 lines of context.
public static class ReviewQuestionPrompt
{
    public const int MaxPromptChars = 60_000;

    public const int ContextLines = 20;

    // In a cut-down section the diff is capped too, so a rewritten file still leaves room for content.
    public const int MaxDiffLinesWhenCut = 300;

    public const string ResourceName = "Paarde.Core.Prompts.ReviewQuestionsV1.txt";

    private static readonly Lazy<string> Instructions = new(() =>
    {
        using var stream = typeof(ReviewQuestionPrompt).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded prompt '{ResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    });

    public static string InstructionText => Instructions.Value;

    // Each input becomes one section. wholeDocument marks a spec approval check, where the question
    // is about the document rather than a change (R4.2). questionsFor says how many questions each
    // file's heading asks for (specs/clean-flow-ui R4.6: a spec document's quiz needs a bigger pool);
    // the default is ReviewQuestionCounts.CodeFile.
    public static IReadOnlyList<string> Build(IReadOnlyList<ReviewInput> files, bool wholeDocument = false, Func<ReviewInput, int>? questionsFor = null)
    {
        var header = InstructionText.TrimEnd() + "\n";
        var budget = MaxPromptChars - header.Length;
        var batches = new List<string>();
        var current = new StringBuilder();

        foreach (var file in files)
        {
            var count = questionsFor?.Invoke(file) ?? ReviewQuestionCounts.CodeFile;
            var section = Section(file, wholeDocument, count, full: true);
            if (section.Length > budget)
            {
                section = Section(file, wholeDocument, count, full: false);
                if (section.Length > budget)
                {
                    section = section[..budget];
                }
            }

            if (current.Length > 0 && current.Length + section.Length > budget)
            {
                batches.Add(header + current);
                current.Clear();
            }

            current.Append(section);
        }

        if (current.Length > 0)
        {
            batches.Add(header + current);
        }

        return batches;
    }

    private static string Section(ReviewInput file, bool wholeDocument, int questionCount, bool full)
    {
        var sb = new StringBuilder();
        sb.Append("\n## File: ").Append(file.FilePath);
        if (wholeDocument)
        {
            sb.Append(" (whole document)");
        }

        sb.Append(" — ").Append(questionCount).Append(" questions\n");
        if (!wholeDocument)
        {
            sb.Append("\n### Diff (+ added, - removed)\n```diff\n");
            var changes = file.Diff.Where(l => l.Kind != DiffLineKind.Unchanged).ToList();
            var shown = full ? changes.Count : Math.Min(changes.Count, MaxDiffLinesWhenCut);
            foreach (var line in changes.Take(shown))
            {
                sb.Append(line.Kind == DiffLineKind.Added ? '+' : '-').Append(line.Text.TrimEnd('\r')).Append('\n');
            }

            if (shown < changes.Count)
            {
                sb.Append("… (").Append(changes.Count - shown).Append(" more changed lines)\n");
            }

            sb.Append("```\n");
        }

        sb.Append(full ? "\n### Content (numbered)\n```\n" : "\n### Content around the changes (numbered)\n```\n");
        var lines = file.SelectedContent.Split('\n');
        var keep = full || wholeDocument ? null : LinesNearChanges(file, lines.Length);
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
            sb.Append(i + 1).Append(": ").Append(lines[i].TrimEnd('\r')).Append('\n');
        }

        sb.Append("```\n");
        return sb.ToString();
    }

    private static HashSet<int> LinesNearChanges(ReviewInput file, int lineCount)
    {
        var keep = new HashSet<int>();
        var line = 0;
        foreach (var d in file.Diff)
        {
            if (d.Kind == DiffLineKind.Removed)
            {
                AddRange(keep, Math.Max(line, 1), lineCount);
                continue;
            }

            line++;
            if (d.Kind == DiffLineKind.Added)
            {
                AddRange(keep, line, lineCount);
            }
        }

        return keep;
    }

    private static void AddRange(HashSet<int> keep, int center, int lineCount)
    {
        for (var i = Math.Max(1, center - ContextLines); i <= Math.Min(lineCount, center + ContextLines); i++)
        {
            keep.Add(i);
        }
    }
}

// specs/clean-flow-ui R4.6: how many questions to ask the agent for per file. A spec document's quiz
// asks 3 and replaces a wrong answer with a new question, so its pool is twice that.
public static class ReviewQuestionCounts
{
    public const int CodeFile = 3;

    public const int SpecDocument = 6;
}

// specs/clean-flow-ui R4.7: a quiz is 3 questions, or as many distinct ones as a short document allows.
public static class QuizPlan
{
    public const int TargetLength = 3;

    public static int Length(int distinctValidQuestions) => Math.Clamp(distinctValidQuestions, 0, TargetLength);
}

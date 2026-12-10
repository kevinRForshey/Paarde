using System.Text.RegularExpressions;
using Paarde.Core.Models;
using Paarde.Core.Specs;

namespace Paarde.Core.Review;

// specs/enforced-code-review R3.9–R3.11: multiple-choice questions built from a file and its diff
// with no LLM call, for when question generation fails. Every question has one correct answer and
// three distinct wrong ones from the same material; a kind with too little material is skipped.
// An empty result means the file can't be asked about and stays blocked (R3.10).
public static partial class LocalQuestionGenerator
{
    public const int MinimumCandidateLength = 12;

    private const int MaxOptionLength = 160;

    private const int PerKind = 3;

    // changeSet supplies distractors for a brand-new file. phase says how to read a spec
    // document; null means a code file (or, for other Markdown, the design-style questions).
    public static IReadOnlyList<ReviewQuestion> Generate(ReviewInput file, IReadOnlyList<ReviewInput> changeSet, SpecPhase? phase, Random random, bool wholeDocument = false)
    {
        var questions = phase switch
        {
            SpecPhase.Requirements => RequirementsQuestions(file, random).Concat(SectionQuestions(file, random)),
            SpecPhase.Tasks => TasksQuestions(file, changeSet, random).Concat(SectionQuestions(file, random)),
            SpecPhase.Design => SectionQuestions(file, random),
            _ when IsMarkdown(file.FilePath) => SectionQuestions(file, random),
            _ when wholeDocument => NewFileQuestions(file, changeSet, random),
            _ => CodeQuestions(file, changeSet, random),
        };

        return questions.ToList();
    }

    // "Which of these lines does this change add / remove?", or for a new file "…is in this new file?"
    private static IEnumerable<ReviewQuestion> CodeQuestions(ReviewInput file, IReadOnlyList<ReviewInput> changeSet, Random random)
    {
        if (string.IsNullOrEmpty(file.OriginalContent))
        {
            foreach (var q in NewFileQuestions(file, changeSet, random))
            {
                yield return q;
            }

            yield break;
        }

        var newLineNumbers = AddedLineNumbers(file.Diff);
        var added = Candidates(file.Diff.Where(l => l.Kind == DiffLineKind.Added).Select(l => l.Text));
        var removed = Candidates(file.Diff.Where(l => l.Kind == DiffLineKind.Removed).Select(l => l.Text));
        var unchanged = Candidates(file.Diff.Where(l => l.Kind == DiffLineKind.Unchanged).Select(l => l.Text));

        var addDistractors = Without(removed.Concat(unchanged), added);
        foreach (var correct in Take(added, random))
        {
            if (Build(file.FilePath, "Which of these lines does this change add?", correct, addDistractors, random,
                    "This line is new in the change.", newLineNumbers.GetValueOrDefault(correct)) is { } q)
            {
                yield return q;
            }
        }

        var removeDistractors = Without(added.Concat(unchanged), removed);
        foreach (var correct in Take(removed, random))
        {
            if (Build(file.FilePath, "Which of these lines does this change remove?", correct, removeDistractors, random,
                    "This line is in the original file and the change deletes it.", 0) is { } q)
            {
                yield return q;
            }
        }
    }

    private static IEnumerable<ReviewQuestion> NewFileQuestions(ReviewInput file, IReadOnlyList<ReviewInput> changeSet, Random random)
    {
        var lines = file.SelectedContent.Split('\n');
        var own = Candidates(lines);
        var others = Without(
            changeSet.Where(f => !ReviewGate.SamePath(f.FilePath, file.FilePath)).SelectMany(f => Candidates(f.SelectedContent.Split('\n'))),
            own);
        foreach (var correct in Take(own, random))
        {
            var line = Array.FindIndex(lines, l => Clean(l) == correct) + 1;
            if (Build(file.FilePath, "Which of these lines is in this new file?", correct, others, random,
                    "The other lines come from other files in this change.", line) is { } q)
            {
                yield return q;
            }
        }
    }

    // "Which requirement says: '…'?" (IDs as options) and "What does R2.3 say?" (texts as options).
    private static IEnumerable<ReviewQuestion> RequirementsQuestions(ReviewInput file, Random random)
    {
        var index = RequirementIndex.Parse(file.SelectedContent);
        var withText = index.Ids
            .Select(id => (Id: id, Text: Truncate(index.TextOf(id))))
            .Where(r => Meaningful(r.Text))
            .GroupBy(r => r.Text, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .ToList();
        if (withText.Count < ReviewQuestion.OptionCount)
        {
            yield break;
        }

        var lines = file.SelectedContent.Split('\n');
        foreach (var (id, text) in Take(withText, random))
        {
            var line = LineOf(lines, id);
            if (Build(file.FilePath, $"Which requirement says: \"{text}\"?", id, withText.Select(r => r.Id).Where(o => o != id).ToList(), random,
                    $"{id} says this.", line) is { } byText)
            {
                yield return byText;
            }

            if (Build(file.FilePath, $"What does {id} say?", text, withText.Select(r => r.Text).Where(o => o != text).ToList(), random,
                    $"That's the text of {id}.", line) is { } byId)
            {
                yield return byId;
            }
        }
    }

    // "Which requirement does task T5 cover?" for tasks with references, otherwise "Which of these
    // is a task in this list?" (R3.11).
    private static IEnumerable<ReviewQuestion> TasksQuestions(ReviewInput file, IReadOnlyList<ReviewInput> changeSet, Random random)
    {
        var tasks = ReadTasks(file.SelectedContent);
        var allRefs = tasks.SelectMany(t => t.Refs).Distinct().ToList();
        var asked = false;
        foreach (var task in Take(tasks.Where(t => t.Refs.Count > 0).ToList(), random))
        {
            var label = Truncate(BuildTaskLabel(task.Title));
            var distractors = allRefs.Where(r => !task.Refs.Contains(r) && !task.Refs.Any(own => r.StartsWith(own + ".", StringComparison.Ordinal) || own.StartsWith(r + ".", StringComparison.Ordinal))).ToList();
            var correct = task.Refs[random.Next(task.Refs.Count)];
            if (Build(file.FilePath, $"Which requirement does this task cover: \"{label}\"?", correct, distractors, random,
                    $"The task lists {string.Join(", ", task.Refs)}.", task.Line) is { } q)
            {
                asked = true;
                yield return q;
            }
        }

        if (asked)
        {
            yield break;
        }

        // T22: tasks with no references. Wrong options are other files' tasks, then headings and
        // requirement text, so they read like tasks without being in this list.
        var own = tasks.Select(t => Truncate(BuildTaskLabel(t.Title))).Where(Meaningful).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var others = changeSet.Where(f => !ReviewGate.SamePath(f.FilePath, file.FilePath) && IsMarkdown(f.FilePath)).ToList();
        var pool = Without(
            others.SelectMany(f => ReadTasks(f.SelectedContent)).Select(t => Truncate(BuildTaskLabel(t.Title)))
                .Concat(HeadingsAndText(file.SelectedContent).Headings)
                .Concat(others.SelectMany(f => HeadingsAndText(f.SelectedContent).Text))
                .Where(Meaningful),
            own);
        foreach (var correct in Take(own, random))
        {
            var task = tasks.First(t => string.Equals(Truncate(BuildTaskLabel(t.Title)), correct, StringComparison.OrdinalIgnoreCase));
            if (Build(file.FilePath, "Which of these is a task in this list?", correct, pool, random,
                    "The other options aren't tasks in this file.", task.Line) is { } q)
            {
                yield return q;
            }
        }
    }

    // Each checkbox item, with the requirement references from its first line and the lines that
    // continue it. A wrapped "_(R1.1, R1.2)_" line counts; a dated "_2026-12-10: …_" note and
    // anything after it doesn't, since notes mention requirements the task doesn't cover.
    private static List<(string Title, IReadOnlyList<string> Refs, int Line)> ReadTasks(string content)
    {
        var lines = content.Split('\n');
        var tasks = new List<(string Title, IReadOnlyList<string> Refs, int Line)>();
        for (var i = 0; i < lines.Length; i++)
        {
            var match = TaskPattern().Match(lines[i].TrimEnd('\r'));
            if (!match.Success)
            {
                continue;
            }

            var title = match.Groups["title"].Value.Trim();
            var text = new System.Text.StringBuilder(title);
            for (var j = i + 1; j < lines.Length; j++)
            {
                var next = lines[j].TrimEnd('\r');
                if (next.Length == 0 || !char.IsWhiteSpace(next[0]) || TaskPattern().IsMatch(next) || DatedNotePattern().IsMatch(next))
                {
                    break;
                }

                text.Append(' ').Append(next.Trim());
            }

            var refs = ReferencePattern().Matches(text.ToString()).Select(m => m.Value.ToUpperInvariant()).Distinct().ToList();
            tasks.Add((title, refs, i + 1));
        }

        return tasks;
    }

    // A Markdown document's headings, and its other meaningful lines with list markers stripped.
    // Fenced code and tables are skipped.
    private static (List<string> Headings, List<string> Text) HeadingsAndText(string content)
    {
        var headings = new List<string>();
        var text = new List<string>();
        var inFence = false;
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence || line.TrimStart().StartsWith('|') || TaskPattern().IsMatch(line))
            {
                continue;
            }

            var heading = HeadingPattern().Match(line);
            if (heading.Success)
            {
                headings.Add(Truncate(heading.Groups["text"].Value.Trim()));
            }
            else if (Clean(StripListMarker(line)) is var cleaned && Meaningful(cleaned))
            {
                text.Add(cleaned);
            }
        }

        return (headings, text);
    }

    // "Which section contains: '…'?" with the document's headings as options.
    private static IEnumerable<ReviewQuestion> SectionQuestions(ReviewInput file, Random random)
    {
        var sections = new List<(string Heading, List<(string Text, int Line)> Sentences)>();
        var lines = file.SelectedContent.Split('\n');
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            var heading = HeadingPattern().Match(line);
            if (heading.Success)
            {
                sections.Add((Truncate(heading.Groups["text"].Value.Trim()), []));
            }
            else if (sections.Count > 0 && !line.TrimStart().StartsWith('|') && Clean(StripListMarker(line)) is var text && Meaningful(text))
            {
                sections[^1].Sentences.Add((Truncate(text), i + 1));
            }
        }

        var headings = sections.Select(s => s.Heading).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (headings.Count < ReviewQuestion.OptionCount)
        {
            yield break;
        }

        // Sentences that appear under one heading only, so the answer is unambiguous.
        var counts = sections.SelectMany(s => s.Sentences.Select(x => x.Text)).GroupBy(t => t, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var candidates = sections
            .Where(s => s.Heading.Length > 0)
            .SelectMany(s => s.Sentences.Where(x => counts[x.Text] == 1).Select(x => (s.Heading, x.Text, x.Line)))
            .ToList();
        foreach (var (heading, text, line) in Take(candidates, random))
        {
            if (Build(file.FilePath, $"Which section contains: \"{text}\"?", heading, headings.Where(h => !string.Equals(h, heading, StringComparison.OrdinalIgnoreCase)).ToList(), random,
                    $"It's under \"{heading}\".", line) is { } q)
            {
                yield return q;
            }
        }
    }

    private static ReviewQuestion? Build(string path, string text, string correct, IReadOnlyList<string> distractorPool, Random random, string explanation, int line)
    {
        var distractors = distractorPool
            .Where(d => !string.Equals(d.Trim(), correct.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (distractors.Count < ReviewQuestion.OptionCount - 1)
        {
            return null;
        }

        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(distractors));
        var options = new List<string> { correct };
        options.AddRange(distractors.Take(ReviewQuestion.OptionCount - 1));
        var question = new ReviewQuestion(path, text, options, 0, explanation, line, line, QuestionSource.Local);
        return QuestionPicker.Shuffle(question, random);
    }

    private static List<T> Take<T>(IReadOnlyList<T> items, Random random)
    {
        var copy = items.ToList();
        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(copy));
        return copy.Take(PerKind).ToList();
    }

    // R3.11: a line counts when it has at least 12 non-whitespace characters and a letter or digit.
    internal static List<string> Candidates(IEnumerable<string> lines) =>
        lines.Select(Clean).Where(Meaningful).Distinct(StringComparer.Ordinal).ToList();

    private static List<string> Without(IEnumerable<string> pool, IReadOnlyList<string> exclude)
    {
        var excluded = new HashSet<string>(exclude, StringComparer.OrdinalIgnoreCase);
        return pool.Where(p => !excluded.Contains(p)).Distinct(StringComparer.Ordinal).ToList();
    }

    internal static bool Meaningful(string text) =>
        text.Count(c => !char.IsWhiteSpace(c)) >= MinimumCandidateLength && text.Any(char.IsLetterOrDigit);

    private static string Clean(string line) => Truncate(line.Trim());

    private static string Truncate(string text) =>
        text.Length <= MaxOptionLength ? text : text[..(MaxOptionLength - 1)].TrimEnd() + "…";

    private static string StripListMarker(string line) => ListMarkerPattern().Replace(line, string.Empty);

    private static string BuildTaskLabel(string title) => SpecBuildContext.DisplayTitle(title);

    private static bool IsMarkdown(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase);

    private static int LineOf(string[] lines, string id)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            if (Regex.IsMatch(lines[i], $@"(?<![\w.]){Regex.Escape(id)}(?![\w]|\.\d)", RegexOptions.IgnoreCase))
            {
                return i + 1;
            }
        }

        return 0;
    }

    // Line number in the new content of each added line's cleaned text (first occurrence).
    private static Dictionary<string, int> AddedLineNumbers(IReadOnlyList<DiffLine> diff)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var line = 0;
        foreach (var d in diff)
        {
            if (d.Kind == DiffLineKind.Removed)
            {
                continue;
            }

            line++;
            if (d.Kind == DiffLineKind.Added)
            {
                result.TryAdd(Clean(d.Text), line);
            }
        }

        return result;
    }

    [GeneratedRegex(@"^\s*(?:[-*+]|\d+[.)])\s+\[[ xX]\]\s+(?<title>.+)$")]
    private static partial Regex TaskPattern();

    [GeneratedRegex(@"^\s*_?\d{4}-\d{2}-\d{2}\b")]
    private static partial Regex DatedNotePattern();

    [GeneratedRegex(@"(?<![\w.])R\d+(?:\.\d+)*(?![\w]|\.\d)")]
    private static partial Regex ReferencePattern();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(?<text>.+?)\s*#*\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^\s*(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?")]
    private static partial Regex ListMarkerPattern();
}

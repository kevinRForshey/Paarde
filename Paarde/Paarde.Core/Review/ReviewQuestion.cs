using System.Text.Json;

namespace Paarde.Core.Review;

public enum QuestionSource
{
    Llm,
    Local,
}

// specs/enforced-code-review R3.1: one multiple-choice question about one file. Lines are 1-based
// in the file's selected content; 0 means the question isn't about a particular line.
public sealed record ReviewQuestion(
    string FilePath,
    string Text,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    string Explanation,
    int StartLine,
    int EndLine,
    QuestionSource Source = QuestionSource.Llm)
{
    public const int OptionCount = 4;

    public string CorrectAnswer => Options[CorrectIndex];

    public bool HasLines => StartLine > 0;
}

// R3.2: reads the question run's JSON. Tolerates prose or a code fence around the object, like
// StructuredResponseParser. Returns the questions per path as written; validation is separate.
public static class ReviewQuestionParser
{
    public static IReadOnlyDictionary<string, IReadOnlyList<ReviewQuestion>> Parse(string output)
    {
        var result = new Dictionary<string, IReadOnlyList<ReviewQuestion>>(StringComparer.Ordinal);
        var start = output.IndexOf('{');
        var end = output.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return result;
        }

        try
        {
            using var document = JsonDocument.Parse(output[start..(end + 1)]);
            if (!document.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var file in files.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object
                    || !file.TryGetProperty("path", out var pathElement) || pathElement.ValueKind != JsonValueKind.String
                    || !file.TryGetProperty("questions", out var questions) || questions.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var path = pathElement.GetString()!;
                var list = questions.EnumerateArray().Select(q => ReadQuestion(path, q)).OfType<ReviewQuestion>().ToList();
                result[path] = result.TryGetValue(path, out var existing) ? [.. existing, .. list] : list;
            }
        }
        catch (JsonException)
        {
            // Not JSON after all: no questions, which the caller treats as a failed run (R3.8).
        }

        return result;
    }

    private static ReviewQuestion? ReadQuestion(string path, JsonElement q)
    {
        if (q.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var text = String(q, "text");
        var options = q.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array
            ? o.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() ?? string.Empty : string.Empty).ToList()
            : [];
        var correct = q.TryGetProperty("correct", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var ci) ? ci : -1;
        int start = 0, end = 0;
        if (q.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array)
        {
            var numbers = lines.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out _)).Select(e => e.GetInt32()).ToList();
            if (numbers.Count > 0)
            {
                start = numbers[0];
                end = numbers.Count > 1 ? numbers[1] : numbers[0];
            }
        }

        return new ReviewQuestion(path, text, options, correct, String(q, "explanation"), start, end);
    }

    private static string String(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty).Trim() : string.Empty;
}

// R3.8: drops questions Paarde can't grade or point at.
public static class ReviewQuestionValidator
{
    public static (IReadOnlyList<ReviewQuestion> Valid, IReadOnlyList<string> Dropped) Validate(IEnumerable<ReviewQuestion> questions, int lineCount)
    {
        var valid = new List<ReviewQuestion>();
        var dropped = new List<string>();
        foreach (var question in questions)
        {
            if (Problem(question, lineCount) is { } problem)
            {
                dropped.Add($"{question.FilePath}: {problem}");
            }
            else
            {
                valid.Add(question);
            }
        }

        return (valid, dropped);
    }

    public static string? Problem(ReviewQuestion q, int lineCount)
    {
        if (string.IsNullOrWhiteSpace(q.Text))
        {
            return "no question text";
        }

        if (string.IsNullOrWhiteSpace(q.Explanation))
        {
            return "no explanation";
        }

        if (q.Options.Count != ReviewQuestion.OptionCount || q.Options.Any(string.IsNullOrWhiteSpace))
        {
            return $"needs {ReviewQuestion.OptionCount} non-empty options";
        }

        if (q.Options.Select(o => o.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != ReviewQuestion.OptionCount)
        {
            return "options aren't distinct";
        }

        if (q.CorrectIndex < 0 || q.CorrectIndex >= ReviewQuestion.OptionCount)
        {
            return "correct answer out of range";
        }

        if (q.StartLine < 1 || q.EndLine < q.StartLine || q.EndLine > Math.Max(lineCount, 1))
        {
            return "line range outside the file";
        }

        return null;
    }
}

// R3.4, R3.7: picks a random question nobody has been asked yet and shuffles its options.
public static class QuestionPicker
{
    // asked holds the pool indexes already used. Returns null when the pool is used up.
    public static (ReviewQuestion Question, int PoolIndex)? Pick(IReadOnlyList<ReviewQuestion> pool, ISet<int> asked, Random random)
    {
        var open = Enumerable.Range(0, pool.Count).Where(i => !asked.Contains(i)).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var index = open[random.Next(open.Count)];
        return (Shuffle(pool[index], random), index);
    }

    public static ReviewQuestion Shuffle(ReviewQuestion question, Random random)
    {
        var order = Enumerable.Range(0, question.Options.Count).ToArray();
        random.Shuffle(order);
        var options = order.Select(i => question.Options[i]).ToList();
        return question with { Options = options, CorrectIndex = Array.IndexOf(order, question.CorrectIndex) };
    }
}

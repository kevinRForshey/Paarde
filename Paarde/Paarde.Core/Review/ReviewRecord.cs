namespace Paarde.Core.Review;

// specs/enforced-code-review R7.1: what one file's review looked like when the change was applied.
public sealed record ReviewRecordFile(
    string Path,
    ReviewItemKind Kind,
    bool Reviewed,
    bool Optional,
    int QuestionsAnswered,
    int WrongAnswers,
    QuestionSource? PassedWith,
    // specs/clean-flow-ui R4.13: the quiz's length for a spec document; null for a single question.
    int? QuizLength = null);

// R7.1, R7.2: saved on the run's RunSession after apply, summarized in History.
public sealed record ReviewRecord(
    ReviewMode Mode,
    bool FromRepoPolicy,
    bool WasLarge,
    IReadOnlyList<ReviewRecordFile> Files,
    int QuestionRuns = 0)
{
    public int FilesReviewed => Files.Count(f => f.Kind != ReviewItemKind.SpecCheck && f.Reviewed);

    public int FileCount => Files.Count(f => f.Kind != ReviewItemKind.SpecCheck);

    public int QuestionsAnswered => Files.Sum(f => f.QuestionsAnswered);

    public int WrongAnswers => Files.Sum(f => f.WrongAnswers);

    public static string ModeLabel(ReviewMode mode) => mode switch
    {
        ReviewMode.Required => "Required",
        ReviewMode.SuperStrict => "Super strict",
        _ => "Off",
    };

    // "Reviewed 8/8 · Super strict · 2 retries" (R7.2).
    public string Summary()
    {
        var parts = new List<string>
        {
            $"Reviewed {FilesReviewed}/{FileCount}",
            ModeLabel(Mode) + (FromRepoPolicy ? " (project)" : string.Empty),
        };
        if (WasLarge)
        {
            parts.Add("large change");
        }

        if (WrongAnswers > 0)
        {
            parts.Add(WrongAnswers == 1 ? "1 retry" : $"{WrongAnswers} retries");
        }

        return string.Join(" · ", parts);
    }

    // R7.3: "Paarde-Review: superStrict, 8 files reviewed, 10 questions".
    public string CommitTrailer() =>
        $"Paarde-Review: {ReviewPolicyFile.ModeName(Mode)}, {Plural(FilesReviewed, "file")} reviewed, {Plural(QuestionsAnswered, "question")}";

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
}

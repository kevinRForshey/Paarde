using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Review;
using Paarde.Core.ViewModels;

namespace Paarde.Presentation.ViewModels.Review;

// specs/enforced-code-review T13: one row of the review, a changed file or a large-change spec
// check. IsReviewed is the checkbox; its setter refuses to tick until the row's question is passed
// (R3.6), and CanTickReason says why.
public sealed partial class ReviewItemViewModel : ObservableObject
{
    private ReviewItemProgress _progress = ReviewItemProgress.None;

    public ReviewItemViewModel(ReviewItemPlan plan, ReviewInput input, ProposedFileChangeViewModel? file, ReviewQuestionViewModel? question)
    {
        Plan = plan;
        Input = input;
        File = file;
        Question = question;
        if (question is not null)
        {
            question.Passed += (_, _) =>
            {
                Progress = Progress with { QuestionPassed = true };
            };
        }
    }

    // specs/clean-flow-ui R4.12: a spec document's row asks a quiz. Question is the quiz's current
    // question, so the row's loading and pool checks work as before; only the whole quiz passes it.
    public ReviewItemViewModel(ReviewItemPlan plan, ReviewInput input, ProposedFileChangeViewModel? file, ReviewQuizViewModel quiz)
    {
        Plan = plan;
        Input = input;
        File = file;
        Quiz = quiz;
        Question = quiz.Question;
        quiz.Passed += (_, _) =>
        {
            Progress = Progress with { QuestionPassed = true };
        };
    }

    public ReviewItemPlan Plan { get; private set; }

    public ReviewInput Input { get; private set; }

    // The proposal this row reviews; null for a spec check (the document isn't in the change).
    public ProposedFileChangeViewModel? File { get; }

    public ReviewQuestionViewModel? Question { get; }

    public ReviewQuizViewModel? Quiz { get; }

    public bool HasQuiz => Quiz is not null;

    public bool HasSingleQuestion => Question is not null && Quiz is null;

    // R6.1: the content changed, so the question (or the whole quiz) starts over.
    public Task ResetQuestionsAsync() => Quiz?.ResetAsync() ?? Question?.ResetAsync() ?? Task.CompletedTask;

    public string FilePath => Plan.FilePath;

    public string FileName => Path.GetFileName(FilePath);

    public ReviewItemKind Kind => Plan.Kind;

    public bool IsSpecCheck => Plan.Kind == ReviewItemKind.SpecCheck;

    public bool IsSpecDocument => Plan.IsSpecDocument;

    public bool IsOptional => Plan.Optional;

    public bool NeedsCheckbox => Plan.NeedsCheckbox;

    public bool NeedsQuestion => Plan.NeedsQuestion && Question is not null;

    // "+12 −3" for the list (R2.3).
    public string SizeText => IsSpecCheck ? "spec" : $"+{Input.AddedLines} −{Input.RemovedLines}";

    public ReviewItemProgress Progress
    {
        get => _progress;
        set
        {
            if (SetProperty(ref _progress, value))
            {
                OnPropertyChanged(nameof(IsReviewed));
                OnPropertyChanged(nameof(IsDone));
                OnPropertyChanged(nameof(CanTick));
                OnPropertyChanged(nameof(CanTickReason));
                OnPropertyChanged(nameof(ChangedSinceReview));
                OnPropertyChanged(nameof(StatusText));
                ProgressChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // The checkbox. Refuses true when CanTick is false (R3.6).
    public bool IsReviewed
    {
        get => _progress.Ticked;
        set
        {
            if (value == _progress.Ticked || (value && !CanTick))
            {
                // Tell the view the value it tried to set didn't stick.
                OnPropertyChanged();
                return;
            }

            Progress = _progress with { Ticked = value, ChangedSinceReview = value ? false : _progress.ChangedSinceReview };
        }
    }

    public bool CanTick => ReviewGate.CanTick(Plan, _progress);

    public string? CanTickReason => Plan.NeedsCheckbox && !CanTick
        ? Quiz is not null ? "Pass the quiz about this file first." : "Answer the question about this file first."
        : null;

    public bool IsDone => ReviewGate.IsDone(Plan, _progress);

    // R6.2: "changed since review" next to a row whose tick was cleared by an edit.
    public bool ChangedSinceReview => _progress.ChangedSinceReview;

    public string StatusText => IsDone
        ? (IsOptional && !_progress.Ticked ? "Optional" : "Reviewed")
        : ChangedSinceReview ? "Changed since review" : IsSpecCheck ? (Quiz is not null ? "Quiz to answer" : "Question to answer") : "To review";

    public event EventHandler? ProgressChanged;

    // A re-plan kept this row: take the new plan and input. The caller reconciles progress.
    internal void Update(ReviewItemPlan plan, ReviewInput input)
    {
        Plan = plan;
        Input = input;
        OnPropertyChanged(string.Empty);
    }

    public ReviewRecordFile ToRecord() => new(
        FilePath,
        Kind,
        IsDone && (!IsOptional || _progress.Ticked),
        IsOptional,
        Question?.QuestionsAnswered ?? 0,
        Question?.WrongAnswers ?? 0,
        Question?.PassedWith,
        Quiz?.Length);
}

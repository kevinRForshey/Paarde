using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Review;

public enum QuizDotState
{
    Done,
    Current,
    ToGo,
}

public sealed record QuizDot(QuizDotState State)
{
    public bool IsDone => State == QuizDotState.Done;

    public bool IsCurrent => State == QuizDotState.Current;
}

// specs/clean-flow-ui T15 (R4.3–R4.8, R4.13). A short quiz about one document: Length questions,
// one at a time, drawn from one pool. It wraps a ReviewQuestionViewModel in manual-advance mode
// rather than copying its draw and grade logic. A wrong answer doesn't lose earlier correct ones;
// Next brings a different question in its place.
public sealed partial class ReviewQuizViewModel : ObservableObject
{
    public ReviewQuizViewModel(Func<bool, Task<QuestionPool>> loadPool, Random? random = null)
    {
        Question = new ReviewQuestionViewModel(loadPool, random, advanceManually: true);
        Question.Passed += OnQuestionPassed;
        Question.PropertyChanged += OnQuestionChanged;
        UpdateDots();
    }

    public ReviewQuestionViewModel Question { get; }

    public ObservableCollection<QuizDot> Dots { get; } = [];

    // Until the pool loads, the target length (R4.9 uses it for the footer label).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(IsShortDocument), nameof(ShortDocumentNote), nameof(CurrentNumber))]
    private int _length = QuizPlan.TargetLength;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(CurrentNumber))]
    private int _correctCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private bool _isPassed;

    public int CurrentNumber => Math.Min(CorrectCount + 1, Math.Max(Length, 1));

    public string ProgressText => IsPassed ? "Quiz passed" : $"Question {CurrentNumber} of {Length}";

    // R4.7: fewer distinct questions than the target, but at least one.
    public bool IsShortDocument => Length is > 0 and < QuizPlan.TargetLength;

    public string ShortDocumentNote => Length == 1
        ? "This document is short, so the quiz has 1 question."
        : $"This document is short, so the quiz has {Length} questions.";

    public bool IsBlocked => Question.IsBlocked;

    public bool IsLoading => Question.IsLoading;

    // R4.13: summed across the quiz.
    public int QuestionsAnswered => Question.QuestionsAnswered;

    public int WrongAnswers => Question.WrongAnswers;

    // Shown once a question has been graded and the quiz isn't over yet.
    public bool CanGoNext => !IsPassed && !Question.IsLoading && (Question.IsPassed || Question.IsAwaitingNext);

    // R4.5: after a wrong answer, Show in document scrolls to the question's lines. False where the
    // page shows the document in a form without source lines (the Spec step's task checklist).
    public bool ShowsDocument { get; init; } = true;

    public bool CanShowInDocument => ShowsDocument && Question.IsAwaitingNext && Question.HasLines;

    public event EventHandler? Passed;

    public async Task LoadAsync()
    {
        await Question.LoadAsync();
        UpdateLength();
    }

    // R4.8: the document changed, so the quiz starts over.
    public async Task ResetAsync()
    {
        CorrectCount = 0;
        IsPassed = false;
        await Question.ResetAsync();
        UpdateLength();
        UpdateDots();
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private Task NextAsync() => Question.AdvanceAsync();

    // Enter: submit when an option is picked, otherwise go to the next question (R4.11).
    public async Task PrimaryActionAsync()
    {
        if (Question.SubmitCommand.CanExecute(null))
        {
            await Question.SubmitCommand.ExecuteAsync(null);
        }
        else if (NextCommand.CanExecute(null))
        {
            await NextCommand.ExecuteAsync(null);
        }
    }

    private void OnQuestionPassed(object? sender, EventArgs e)
    {
        CorrectCount++;
        if (CorrectCount >= Length)
        {
            IsPassed = true;
            UpdateDots();
            Passed?.Invoke(this, EventArgs.Empty);
            return;
        }

        UpdateDots();
    }

    private void OnQuestionChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReviewQuestionViewModel.PoolVersion):
                // A pool that loads before any correct answer (first load, Ask the agent again on a
                // blocked or local pool) sets the length. A refill mid-quiz keeps it.
                if (CorrectCount == 0)
                {
                    UpdateLength();
                }

                OnPropertyChanged(nameof(IsBlocked));
                break;
            case nameof(ReviewQuestionViewModel.IsLoading):
                OnPropertyChanged(nameof(IsLoading));
                OnPropertyChanged(nameof(IsBlocked));
                NotifyNext();
                break;
            case nameof(ReviewQuestionViewModel.IsPassed):
                NotifyNext();
                break;
            case nameof(ReviewQuestionViewModel.IsAwaitingNext):
                NotifyNext();
                OnPropertyChanged(nameof(CanShowInDocument));
                break;
            case nameof(ReviewQuestionViewModel.QuestionsAnswered):
                OnPropertyChanged(nameof(QuestionsAnswered));
                break;
            case nameof(ReviewQuestionViewModel.WrongAnswers):
                OnPropertyChanged(nameof(WrongAnswers));
                break;
        }
    }

    private void NotifyNext()
    {
        OnPropertyChanged(nameof(CanGoNext));
        NextCommand.NotifyCanExecuteChanged();
    }

    private void UpdateLength()
    {
        Length = Question.IsBlocked ? 0 : QuizPlan.Length(Question.PoolSize);
        UpdateDots();
    }

    private void UpdateDots()
    {
        Dots.Clear();
        for (var i = 0; i < Length; i++)
        {
            Dots.Add(new QuizDot(i < CorrectCount ? QuizDotState.Done : i == CorrectCount ? QuizDotState.Current : QuizDotState.ToGo));
        }
    }
}

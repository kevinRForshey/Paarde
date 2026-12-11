using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Review;

public sealed partial class ReviewOptionViewModel(int index, string text) : ObservableObject
{
    public int Index { get; } = index;

    // "1", "2"… for the 1–4 keyboard shortcut (NFR-4).
    public string Key => (Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string Text { get; } = text;

    // specs/clean-flow-ui R4.11, NFR-5: "Option 1: <text>" for screen readers.
    public string AccessibleName => $"Option {Key}: {Text}";

    [ObservableProperty]
    private bool _isSelected;
}

// specs/enforced-code-review T12 (R3.4, R3.6, R3.7, R3.9, R3.10). One file's question: draws a random
// question from the pool, grades it locally, and draws a different one after a wrong answer. When
// the pool is used up, or the pool is local/blocked and the user asks, it asks for a fresh pool.
public sealed partial class ReviewQuestionViewModel : ObservableObject
{
    private readonly Func<bool, Task<QuestionPool>> _loadPool;
    private readonly Random _random;
    private readonly bool _advanceManually;
    private readonly HashSet<int> _asked = [];
    private QuestionPool _pool = new([], false, null);

    // loadPool(refresh) gets the pool; refresh asks for a new one instead of the cached one.
    // advanceManually (specs/clean-flow-ui R4.5, used by the quiz): a wrong answer keeps its question
    // on screen, so Show lines still points at it, until AdvanceAsync draws the next one.
    public ReviewQuestionViewModel(Func<bool, Task<QuestionPool>> loadPool, Random? random = null, bool advanceManually = false)
    {
        _loadPool = loadPool;
        _random = random ?? Random.Shared;
        _advanceManually = advanceManually;
    }

    public ObservableCollection<ReviewOptionViewModel> Options { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuestionText), nameof(LinesText), nameof(HasLines), nameof(IsLocal))]
    private ReviewQuestion? _current;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private int _selectedIndex = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFeedback))]
    private bool? _lastAnswerCorrect;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isPassed;

    // Manual advance only: a wrong answer was graded and the question waits for AdvanceAsync.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isAwaitingNext;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(TryAgainCommand))]
    private bool _isLoading;

    [ObservableProperty]
    private string _feedback = string.Empty;

    [ObservableProperty]
    private string? _problem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocal), nameof(IsBlocked))]
    [NotifyCanExecuteChangedFor(nameof(TryAgainCommand))]
    private int _poolVersion;

    [ObservableProperty]
    private int _questionsAnswered;

    [ObservableProperty]
    private int _wrongAnswers;

    public bool HasFeedback => LastAnswerCorrect is not null;

    public bool HasLines => Current?.HasLines == true;

    public string QuestionText => Current?.Text ?? string.Empty;

    public string? LinesText => Current is { HasLines: true } q
        ? q.StartLine == q.EndLine ? $"Line {q.StartLine}" : $"Lines {q.StartLine}–{q.EndLine}"
        : null;

    // R3.9: the note that this question came from the change itself, not the LLM.
    public bool IsLocal => Current?.Source == QuestionSource.Local;

    // R3.10: no question could be built, so the row can't be completed yet.
    public bool IsBlocked => !IsLoading && _pool.IsBlocked && PoolVersion > 0;

    public QuestionSource? PassedWith { get; private set; }

    // Distinct questions in the current pool, which sets a quiz's length (specs/clean-flow-ui R4.7).
    public int PoolSize => _pool.Questions.Select(q => q.Text).Distinct(StringComparer.Ordinal).Count();

    // Raised when IsPassed becomes true, so the row can re-evaluate the gate.
    public event EventHandler? Passed;

    // Shows the lines a question is about (Show lines).
    public event EventHandler<ReviewQuestion>? ShowLinesRequested;

    public Task LoadAsync() => LoadPoolAsync(refresh: false);

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (Current is not { } question || SelectedIndex < 0)
        {
            return;
        }

        QuestionsAnswered++;
        if (SelectedIndex == question.CorrectIndex)
        {
            LastAnswerCorrect = true;
            Feedback = $"✓ Correct. {question.Explanation}";
            IsPassed = true;
            PassedWith = question.Source;
            Passed?.Invoke(this, EventArgs.Empty);
            return;
        }

        // R3.7: show the right answer, then move to a different question.
        WrongAnswers++;
        LastAnswerCorrect = false;
        Feedback = $"✗ The answer was \"{question.CorrectAnswer}\". {question.Explanation}";
        if (_advanceManually)
        {
            IsAwaitingNext = true;
            return;
        }

        if (!Draw())
        {
            await LoadPoolAsync(refresh: true);
        }
    }

    private bool CanSubmit() => !IsPassed && !IsAwaitingNext && !IsLoading && Current is not null && SelectedIndex >= 0;

    // specs/clean-flow-ui T14 (R4.4, R4.5): the quiz's Next question. Draws an unasked question from
    // the same pool, or a fresh pool once this one is used up. Single-question rows never call it.
    public async Task AdvanceAsync()
    {
        IsPassed = false;
        PassedWith = null;
        LastAnswerCorrect = null;
        Feedback = string.Empty;
        IsAwaitingNext = false;
        if (!Draw())
        {
            await LoadPoolAsync(refresh: true);
        }
    }

    // R3.9, R3.10: ask the LLM again, replacing a local or empty pool.
    [RelayCommand(CanExecute = nameof(CanTryAgain))]
    private Task TryAgainAsync() => LoadPoolAsync(refresh: true);

    private bool CanTryAgain() => !IsLoading && !IsPassed && (_pool.IsBlocked || _pool.UsedFallback);

    [RelayCommand]
    private void ShowLines()
    {
        if (Current is { HasLines: true } question)
        {
            ShowLinesRequested?.Invoke(this, question);
        }
    }

    // Picks option i (keys 1–4). Ignored once passed.
    public void Choose(int index)
    {
        if (!IsPassed && !IsAwaitingNext && index >= 0 && index < Options.Count)
        {
            SelectedIndex = index;
        }
    }

    partial void OnSelectedIndexChanged(int value)
    {
        foreach (var option in Options)
        {
            option.IsSelected = option.Index == value;
        }
    }

    // R6.1: the content changed, so the passed answer no longer counts.
    public async Task ResetAsync()
    {
        IsPassed = false;
        PassedWith = null;
        LastAnswerCorrect = null;
        Feedback = string.Empty;
        IsAwaitingNext = false;
        _asked.Clear();
        await LoadPoolAsync(refresh: false);
    }

    private async Task LoadPoolAsync(bool refresh)
    {
        IsLoading = true;
        try
        {
            _pool = await _loadPool(refresh);
        }
        finally
        {
            IsLoading = false;
        }

        _asked.Clear();
        Problem = _pool.Problem;
        OnPropertyChanged(nameof(PoolSize));
        PoolVersion++;
        if (!Draw())
        {
            Current = null;
            Options.Clear();
        }

        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(IsLocal));
    }

    private bool Draw()
    {
        if (QuestionPicker.Pick(_pool.Questions, _asked, _random) is not { } pick)
        {
            return false;
        }

        _asked.Add(pick.PoolIndex);
        Current = pick.Question;
        Options.Clear();
        for (var i = 0; i < pick.Question.Options.Count; i++)
        {
            Options.Add(new ReviewOptionViewModel(i, pick.Question.Options[i]));
        }

        SelectedIndex = -1;
        OnPropertyChanged(nameof(IsLocal));
        return true;
    }
}

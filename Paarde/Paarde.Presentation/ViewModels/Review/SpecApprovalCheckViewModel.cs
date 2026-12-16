using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Specs;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Review;

// specs/enforced-code-review R4.2: the review shown in a spec phase, in place of Approve, until it's
// passed. specs/clean-flow-ui R4.2–R4.4: it's a short quiz now, and a pass is remembered for this
// content (R4.8) and turns the footer into Approve; it doesn't approve by itself.
public sealed partial class SpecApprovalCheckViewModel : ObservableObject
{
    private readonly SpecApprovalChecks _checks;
    private readonly Func<Task> _onPassed;

    public SpecApprovalCheckViewModel(SpecApprovalChecks checks, SpecPhase phase, string documentPath, string relativePath, string text, string projectFolder, Func<Task> onPassed)
    {
        _checks = checks;
        _onPassed = onPassed;
        Phase = phase;
        DocumentPath = documentPath;
        RelativePath = relativePath;
        Text = text;
        ContentHash = SpecApprovalChecks.HashOf(phase, text);
        Quiz = new ReviewQuizViewModel(refresh => checks.LoadPoolAsync(relativePath, phase, text, projectFolder, refresh), checks.Random)
        {
            ShowsDocument = phase != SpecPhase.Tasks,
        };
        Quiz.Passed += OnPassed;
        Quiz.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReviewQuizViewModel.IsPassed))
            {
                OnPropertyChanged(nameof(IsPassed));
            }
        };
    }

    public SpecPhase Phase { get; }

    public string DocumentPath { get; }

    public string RelativePath { get; }

    public string Text { get; }

    public string ContentHash { get; }

    public ReviewQuizViewModel Quiz { get; }

    public bool IsPassed => Quiz.IsPassed;

    public string Heading => $"Quiz: {Path.GetFileName(DocumentPath)}";

    // Raised by the Spec step's "Answer N questions to approve" button, so the view can move focus to
    // the quiz.
    public event EventHandler? FocusRequested;

    [RelayCommand]
    private void Focus() => FocusRequested?.Invoke(this, EventArgs.Empty);

    private async void OnPassed(object? sender, EventArgs e)
    {
        try
        {
            _checks.MarkPassed(DocumentPath, Phase, Text);
            await _onPassed();
        }
        // Boundary: an async event handler; the approval itself reports its own problems on the page.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Quiz.Question.Feedback = $"Couldn't approve: {ex.Message}";
        }
    }
}

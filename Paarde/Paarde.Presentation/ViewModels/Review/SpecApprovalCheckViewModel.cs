using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Specs;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Review;

// specs/enforced-code-review R4.2: the question shown in a spec phase, in place of Approve, until
// it's answered correctly. A pass is remembered for this content (R4.3) and then Approve carries on.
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
        Question = new ReviewQuestionViewModel(refresh => checks.LoadPoolAsync(relativePath, phase, text, projectFolder, refresh), checks.Random);
        Question.Passed += OnPassed;
    }

    public SpecPhase Phase { get; }

    public string DocumentPath { get; }

    public string RelativePath { get; }

    public string Text { get; }

    public string ContentHash { get; }

    public ReviewQuestionViewModel Question { get; }

    public string Heading => $"Answer a question about {Path.GetFileName(DocumentPath)} to approve it";

    // Raised by the Spec step's "Answer to approve" button, so the view can move focus to the question.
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
            Question.Feedback = $"Couldn't approve: {ex.Message}";
        }
    }
}

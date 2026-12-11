using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Models;
using Paarde.Core.Readiness;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels;

// Epic 35: the guided flow's Spec and Test steps prefill the request through IPromptLauncher; the
// Build step shows RequestSummaryTitle/Items (the plain-language version) instead of the prompt.
public partial class PromptViewModel : IPromptLauncher
{
    [ObservableProperty]
    private string? requestSummaryTitle;

    public ObservableCollection<string> RequestSummaryItems { get; } = new();

    public const string SignInProblemText = "Sign-in problem — see the Project step.";

    // specs/ease-of-use R1.5: the last run failed because the agent isn't signed in. The Build step
    // points at the Project step; the Ready card marks its Signed in row ✕. Cleared by the next run
    // and by Check again.
    [ObservableProperty]
    private bool isSignInProblem;

    public event EventHandler? SignInFailed;

    private void ReportSignInProblem(LlmRunResult result)
    {
        if (!RunFailureClassifier.IsAuthFailure(result))
        {
            return;
        }

        StatusMessage = $"{StatusMessage} {SignInProblemText}";
        IsSignInProblem = true;
        SignInFailed?.Invoke(this, EventArgs.Empty);
    }

    public void SetRequestSummary(string? title, IReadOnlyList<string>? items)
    {
        RequestSummaryItems.Clear();
        foreach (var item in items ?? [])
        {
            RequestSummaryItems.Add(item);
        }

        RequestSummaryTitle = title;
    }
}

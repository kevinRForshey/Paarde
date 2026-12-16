using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Core.Flow;
using Paarde.Core.Models;

namespace Paarde.Presentation.ViewModels;

// One check on the Test step (build, test or an extra command) and its latest result.
public sealed partial class CheckRowViewModel(FlowCheck check) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(Glyph), nameof(IsFailed), nameof(IsPassed), nameof(IsActive))]
    private CheckState state = CheckState.Pending;

    [ObservableProperty]
    private string durationText = string.Empty;

    [ObservableProperty]
    private string output = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExcerpt))]
    private string excerpt = string.Empty;

    [ObservableProperty]
    private bool isExpanded;

    public FlowCheck Check { get; } = check;

    public string Name => Check.Name;

    public string Command => Check.Command;

    public bool IsFailed => State is CheckState.Failed or CheckState.TimedOut or CheckState.Cancelled;

    public bool IsPassed => State == CheckState.Passed;

    public bool IsActive => State == CheckState.Running;

    public bool HasExcerpt => Excerpt.Length > 0;

    public string Glyph => State switch
    {
        CheckState.Passed => "✓",
        CheckState.Failed or CheckState.TimedOut => "✗",
        CheckState.Cancelled => "⊘",
        CheckState.Running => "…",
        CheckState.Skipped => "–",
        _ => "○",
    };

    public string StateText => State switch
    {
        CheckState.TimedOut => "Timed out",
        _ => State.ToString(),
    };

    public void Reset()
    {
        State = CheckState.Pending;
        DurationText = string.Empty;
        Output = string.Empty;
        Excerpt = string.Empty;
        IsExpanded = false;
    }

    public void SetState(CheckState newState) => State = newState;

    public void SetResult(CommandResult result)
    {
        Output = string.Join('\n', new[] { result.StandardOutput, result.StandardError }.Where(s => !string.IsNullOrEmpty(s)));
        DurationText = result.Duration.TotalSeconds < 1 ? "<1s" : $"{result.Duration.TotalSeconds:F1}s";
        State = result.Succeeded ? CheckState.Passed : CheckState.Failed;
        Excerpt = result.Succeeded ? string.Empty : FailureExcerpt.Build(result.StandardOutput, result.StandardError);
        if (Excerpt.Length == 0 && !result.Succeeded)
        {
            Excerpt = $"Exited with code {result.ExitCode} and no output.";
        }

        IsExpanded = !result.Succeeded;
    }
}

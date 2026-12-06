using System.ComponentModel;
using System.Windows.Input;
using Paarde.Core.Flow;

namespace Paarde.Presentation.Contracts.ViewModels;

// Epic 35 R2: a page that is one step of the guided flow. The shell's flow footer shows
// FlowPrimaryLabel as the page's one primary ("next") button and FlowStatus beside it. Raise
// PropertyChanged for these when they change.
public interface IFlowStepPage : INotifyPropertyChanged
{
    FlowStep FlowStep { get; }

    string FlowPrimaryLabel { get; }

    ICommand? FlowPrimaryCommand { get; }

    // True when the primary only moves to another page (safe for the Flow: Next Step shortcut).
    bool FlowPrimaryIsNavigationOnly { get; }

    string? FlowStatus { get; }

    // One sentence telling the user what to do on this page right now; null = the step's default
    // (FlowGuidance.DefaultInstruction).
    string? FlowInstruction => null;

    // The step's own smaller stages (e.g. Implement: Describe → Run → Review & apply), shown under
    // the instruction; null = none.
    IReadOnlyList<FlowSubStep>? FlowSubSteps => null;

    // Optional override for the footer's Back button; null = previous flow step.
    string? FlowBackLabel => null;

    ICommand? FlowBackCommand => null;
}

// One stage inside a flow step, as shown in the guidance band.
public sealed record FlowSubStep(int Number, string Title, StepState State)
{
    public bool IsCurrent => State == StepState.Current;

    public bool IsDone => State == StepState.Done;

    public string Marker => IsDone ? "✓" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

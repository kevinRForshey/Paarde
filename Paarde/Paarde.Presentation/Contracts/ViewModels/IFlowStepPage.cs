using System.ComponentModel;
using System.Windows.Input;
using Paarde.Core.Flow;

namespace Paarde.Presentation.Contracts.ViewModels;

// Epic 35 R2: a page that is one step of the guided flow. The shell's flow footer shows
// FlowPrimaryLabel as the page's one big button; the page header shows FlowInstruction as a
// sentence with FlowHelp under it. FlowStatus is a longer status for tests and tooltips. Raise
// PropertyChanged for these when they change.
public interface IFlowStepPage : INotifyPropertyChanged
{
    FlowStep FlowStep { get; }

    string FlowPrimaryLabel { get; }

    ICommand? FlowPrimaryCommand { get; }

    // True when the primary only moves to another page (safe for the Flow: Next Step shortcut).
    bool FlowPrimaryIsNavigationOnly { get; }

    // specs/ease-of-use R8.1: true when Ctrl+Enter may run the primary: it navigates, drafts, runs
    // the agent or runs checks. Never true for a primary that applies, approves, commits or pushes.
    bool FlowPrimaryIsKeyboardSafe => FlowPrimaryIsNavigationOnly;

    string? FlowStatus { get; }

    // One sentence telling the user what to do on this page right now; null = the step's default
    // (FlowGuidance.DefaultInstruction).
    string? FlowInstruction => null;

    // One short help line under the page header's big sentence; null = none.
    string? FlowHelp => null;

    // specs/passenger-style-shell R5.5: where inside the step the page is, for the step header's
    // "Spec › Tasks" and the status bar's breadcrumb; null = just the step.
    string? FlowLocation => null;

    // True when the page's work is done and the primary has become "Continue →": the footer
    // pulses it once to draw the eye, instead of moving on by itself.
    bool FlowPrimaryPulse => false;

    // Optional override for the footer's Back button; null = previous flow step.
    string? FlowBackLabel => null;

    ICommand? FlowBackCommand => null;
}

using System.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.ViewModels;

namespace Paarde.Presentation.Contracts.Services;

// Epic 35 R2: owns where the user is in Project → Spec → Build → Test → Save (FlowStep Folder,
// Spec, Implement, Test, Git), which steps are done or blocked, the round number of the
// build/test loop and why it looped, and moving between step pages.
public interface IFlowCoordinator : INotifyPropertyChanged
{
    FlowStep CurrentStep { get; }

    int RunNumber { get; }

    string WorkingDirectoryPath { get; }

    // How the current step was entered (the Test page runs its checks on AfterApply / Next).
    FlowEntryReason LastEntryReason { get; }

    // The visible page as a flow step (adapted for existing pages), or null for a tools page.
    IFlowStepPage? ActivePage { get; }

    // Why the flow looped back for the current round ("fix 2 failed checks"); null in round 1.
    string? RoundGoal { get; }

    // The open spec's progress for the rail under Spec ("Design · 2/3", "Tasks 3/8"); null when
    // no spec is open. Set by the Spec step (specs/sdd-workflow R9.4).
    string? SpecProgress { get; }

    void SetSpecProgress(string? text);

    // specs/ease-of-use R4.1: why Build can't run yet ("Approve the design first."); null when it
    // can. Set by the Spec and Build steps from the open spec's gate. Shown as StepState.Waiting.
    string? BuildWaitingReason { get; }

    void SetBuildWaitingReason(string? reason);

    // Raised whenever step states / run number change, so the rail can redraw.
    event EventHandler? StateChanged;

    StepState GetStepState(FlowStep step);

    string? GetBlockedReason(FlowStep step);

    bool IsStepDone(FlowStep step);

    bool GoTo(FlowStep step, FlowEntryReason reason = FlowEntryReason.User);

    // Navigates to a specific page that belongs to a step (e.g. Review inside Implement).
    bool GoToPage(string pageKey, FlowStep step, FlowEntryReason reason = FlowEntryReason.Next);

    // The flow's reason for showing pageKey, or User when it was navigated to some other way.
    FlowEntryReason EntryReasonFor(string pageKey);

    bool GoNext();

    bool GoBack();

    void CompleteStep(FlowStep step);

    // Loops back to Build for another round (after Test's Fix / Next round); goal says why.
    void StartNextRun(FlowEntryReason reason, string? goal = null);

    // Back to the Spec step to change the spec (a new round); later steps are no longer done.
    void ReworkSpec(string? goal = null);

    // Git's Finish flow: every step done, CurrentStep = Done.
    void FinishFlow();

    // Starts a fresh flow on the same folder (Spec is the next step).
    void StartNewFlow();

    // Startup: opens the Spec step if the saved project folder still exists, else the Project step.
    Task ResumeAsync();

    // Called by the shell after every frame navigation.
    void SetActivePage(object? pageViewModel);
}

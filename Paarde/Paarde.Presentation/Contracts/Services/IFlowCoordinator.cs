using System.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.ViewModels;

namespace Paarde.Presentation.Contracts.Services;

// Epic 35 R2: owns where the user is in Folder → Spec → Implement → Test → Git, which steps are
// done or blocked, the run number of the implement/test loop, and moving between step pages.
public interface IFlowCoordinator : INotifyPropertyChanged
{
    FlowStep CurrentStep { get; }

    int RunNumber { get; }

    string WorkingDirectoryPath { get; }

    // How the current step was entered (the Test page runs its checks on AfterApply / Next).
    FlowEntryReason LastEntryReason { get; }

    // The visible page as a flow step (adapted for existing pages), or null for a tools page.
    IFlowStepPage? ActivePage { get; }

    // Shown by the rail after an automatic move, with Undo.
    string? AutoAdvanceNotice { get; }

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

    // Loops back to Implement for another run (after Test's Fix & re-implement / Next run).
    void StartNextRun(FlowEntryReason reason);

    // Back to the Spec step to change the spec; later steps are no longer done.
    void ReworkSpec();

    // Git's Finish flow: every step done, CurrentStep = Done.
    void FinishFlow();

    // Starts a fresh flow on the same folder (Spec is the next step).
    void StartNewFlow();

    // Moves to a step automatically when Settings ▸ Flow ▸ Auto-advance is on, with an Undo notice.
    Task<bool> AutoAdvanceAsync(FlowStep step, FlowEntryReason reason, string notice);

    void UndoAutoAdvance();

    void DismissAutoAdvanceNotice();

    // Called by the shell after every frame navigation.
    void SetActivePage(object? pageViewModel);
}

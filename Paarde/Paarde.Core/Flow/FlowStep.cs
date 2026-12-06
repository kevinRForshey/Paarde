namespace Paarde.Core.Flow;

// Epic 35 (specs/guided-flow): the guided flow's steps, in order. Done is the finished state
// after Git, not a page of its own.
public enum FlowStep
{
    Folder,
    Spec,
    Implement,
    Test,
    Git,
    Done,
}

public enum StepState
{
    Upcoming,
    Current,
    Done,
    Blocked,
}

// Why a step was entered. Pages use it to pick their arrival behavior (e.g. the Test page runs
// its checks on AfterApply when Settings ▸ Flow says so).
public enum FlowEntryReason
{
    User,
    Next,
    Back,
    AfterApply,
    Rework,
    Fix,
}

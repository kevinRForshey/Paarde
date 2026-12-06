namespace Paarde.Core.Flow;

public enum CheckState
{
    Pending,
    Running,
    Passed,
    Failed,
    Skipped,
    TimedOut,
    Cancelled,
}

// R5.1: one command the Test page runs (build, test, or an additional check from Settings ▸ Flow).
public sealed record FlowCheck(string Name, string Command);

using Paarde.Core.Models;

namespace Paarde.Presentation.Models;

// specs/code-mode T3: what IWorkModeService.ModeChanged reports. Raised synchronously on the UI
// thread, only when the mode really changed.
public sealed class WorkModeChangedEventArgs(WorkMode oldMode, WorkMode newMode) : EventArgs
{
    public WorkMode OldMode { get; } = oldMode;

    public WorkMode NewMode { get; } = newMode;
}

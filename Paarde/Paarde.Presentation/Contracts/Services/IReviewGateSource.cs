namespace Paarde.Presentation.Contracts.Services;

// specs/enforced-code-review T14 (R5.7, R5.8): what TutorialViewModel and TutorialStepViewModel
// ask before writing anything. Implemented by CodeReviewViewModel; with no source (or mode Off)
// everything may be applied, as before the epic.
public interface IReviewGateSource
{
    // Every row done. Brings the plan up to date first, so an edit made a moment ago counts.
    bool CanApplyAll();

    // This file's row done (and every large-change spec check).
    bool CanApplyFile(string filePath);

    // Why Apply is disabled, for the footer and the status line. Null when the gate is open.
    string? BlockingReason { get; }

    // Raised on the UI thread whenever the answers above may have changed.
    event EventHandler? GateChanged;
}

// Sent through WeakReferenceMessenger when the gate changes, so short-lived step view models can
// refresh their Apply buttons without TutorialViewModel keeping track of them.
public sealed record ReviewGateChangedMessage;

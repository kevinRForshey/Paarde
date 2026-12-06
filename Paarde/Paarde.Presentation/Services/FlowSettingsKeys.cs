namespace Paarde.Presentation.Services;

// Epic 35 Settings ▸ Flow (specs/guided-flow R1.4, R2.6, R5.1–R5.3, R6.5).
public static class FlowSettingsKeys
{
    // bool?; unset = on in Flow/Wizard mode, off in Editor-focused mode.
    public const string AutoAdvance = "FlowAutoAdvance";

    // bool?; unset = on.
    public const string RunChecksOnArrival = "FlowRunChecksOnArrival";

    // int?; unset = DefaultCheckTimeoutSeconds.
    public const string CheckTimeoutSeconds = "FlowCheckTimeoutSeconds";

    // bool?; unset = off (stop at the first failed check).
    public const string KeepGoingAfterFailure = "FlowKeepGoingAfterFailure";

    // string; one check per line, "Name: command" or just "command".
    public const string AdditionalChecks = "FlowAdditionalChecks";

    // string; tokens {slug}, {date}, {run}. Unset = CommitMessageTemplate.DefaultBranchPattern.
    public const string BranchNamePattern = "FlowBranchNamePattern";

    public const int DefaultCheckTimeoutSeconds = 300;
}

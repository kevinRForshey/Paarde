namespace Paarde.Presentation.Services;

// Epic 35 Settings ▸ Flow (specs/guided-flow R1.4, R2.6, R5.1–R5.3, R6.5).
public static class FlowSettingsKeys
{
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

    // Dictionary<string, string>: project folder → the spec last open there (its folder, or the
    // file of a single-document spec). specs/sdd-workflow T10.
    public const string LastSpecByFolder = "FlowLastSpecByFolder";

    // bool?; set by Save's Finish. Until then the Project step shows How Paarde works (R9.1).
    public const string HasCompletedFirstSpec = "FlowHasCompletedFirstSpec";

    // bool?; the How Paarde works card's Dismiss. Tools ▸ Help clears it.
    public const string HowItWorksDismissed = "FlowHowItWorksDismissed";

    // Dictionary<string, string>: project folder → the last PlanningLevel picked on the describe
    // card. specs/ease-of-use R2.3 (keyed like LastSpecByFolder, not a hash as design §2 sketched).
    public const string LastPlanningByFolder = "FlowLastPlanningByFolder";

    public const int DefaultCheckTimeoutSeconds = 300;
}

namespace Paarde.Presentation.Services;

// specs/token-optimization R1, R5.
public static class TokenOptimizationSettingsKeys
{
    // The toolbar's "Save tokens" checkbox. Off by default: turning it on installs software.
    public const string Enabled = "TokenOptimization.Enabled";

    // The TokenOptimizer names (string[]) picked in the checkbox's menu. Missing = all of them.
    public const string SelectedOptimizers = "TokenOptimization.SelectedOptimizers";

    // True only when Paarde ran `rtk init -g` itself, so turning RTK off never removes a hook the
    // user set up on their own (R3.4).
    public const string RtkConfiguredByPaarde = "TokenOptimization.RtkConfiguredByPaarde";

    // Project path -> the deny rules Paarde added there (Dictionary<string, string[]>), so turning
    // the option off removes exactly those and nothing the user wrote (R4.4).
    public const string ExclusionsAddedByProject = "TokenOptimization.ExclusionsAddedByProject";
}

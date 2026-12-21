namespace Paarde.Presentation.Services;

// specs/code-mode T3 (R2.1, R2.4, R7.2): the work mode's settings. New keys only: the removed
// Interface.Mode key (Epic 26) stays in LegacySettings.RemovedKeys and is never read.
public static class WorkModeSettingsKeys
{
    // Dictionary<string, string>: normalized project folder → "Spec" or "Code". Keyed like
    // FlowSettingsKeys.LastSpecByFolder. A folder with no entry opens in Spec mode (R2.2).
    public const string ModeByFolder = "WorkModeByFolder";

    // bool?; set when the Code mode start page's intro info bar is dismissed (R7.2). Unset = not seen.
    public const string CodeIntroDismissed = "WorkModeCodeIntroDismissed";

    // specs/code-mode T20 (R9.8): Dictionary<string, ManualTask>, normalized project folder → the task
    // being edited by hand there. Keyed with WorkModeService.FolderKey.
    public const string ManualTaskByFolder = "WorkModeManualTaskByFolder";

    // specs/code-mode T4: put in front of PromptViewModel's saved prompt text and attached-paths keys
    // for the Code session's prompt ("Code.SavedPrompt"), so the two sessions don't overwrite each other.
    public const string CodePromptPrefix = "Code.";
}

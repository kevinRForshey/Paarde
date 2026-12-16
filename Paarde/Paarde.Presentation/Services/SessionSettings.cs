namespace Paarde.Presentation.Services;

// Settings that only last while the app runs. The open project is saved so every page can read it
// (WorkingDirectorySettingsKeys), but the app starts with no project or spec open: opening the
// last project again is a pick on the Project step (its recent list, or Open folder). LocalSettingsService drops
// these keys when it loads LocalSettings.json, before anything reads them.
public static class SessionSettings
{
    public static IReadOnlyList<string> Keys { get; } = [WorkingDirectorySettingsKeys.WorkingDirectory];
}

namespace Paarde.Presentation.Models;

public class LocalSettingsOptions
{
    public string? ApplicationDataFolder
    {
        get; set;
    }

    public string? LocalSettingsFile
    {
        get; set;
    }

    // The app starts with no project open (SessionSettings); true reopens the last one, as before.
    // For the WinUI UI tests, which start the app on their sample project
    // (LocalSettingsOptions__ReopenLastProject=true).
    public bool ReopenLastProject
    {
        get; set;
    }
}

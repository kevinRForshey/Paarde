using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/sdd-workflow R8.6: settings older versions of Paarde saved that nothing reads any more.
// They're removed from LocalSettings.json on startup so a stale value can't come back to life.
public static class LegacySettings
{
    // The removed Editor-focused / Flow-Wizard interface switch (Epic 26). Paarde has one shell now.
    public const string InterfaceModeKey = "Interface.Mode";

    public static IReadOnlyList<string> RemovedKeys { get; } = [InterfaceModeKey];

    public static async Task RemoveAsync(ILocalSettingsService settings)
    {
        foreach (var key in RemovedKeys)
        {
            await settings.RemoveSettingAsync(key);
        }
    }
}

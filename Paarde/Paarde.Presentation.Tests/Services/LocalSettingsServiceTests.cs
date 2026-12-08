using Microsoft.Extensions.Options;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// specs/sdd-workflow T23 (R8.6): RemoveSettingAsync, and the startup sweep of retired keys.
public class LocalSettingsServiceTests
{
    private const string Folder = "/paarde-test-settings";

    private readonly FakeFileService _files = new();

    private LocalSettingsService Create() =>
        new(_files, Options.Create(new LocalSettingsOptions { ApplicationDataFolder = Folder, LocalSettingsFile = "settings.json" }));

    [Fact]
    public async Task RemoveSettingAsync_DeletesTheKeyFromTheFile()
    {
        var service = Create();
        await service.SaveSettingAsync("Keep", "yes");
        await service.SaveSettingAsync(LegacySettings.InterfaceModeKey, 1);

        await service.RemoveSettingAsync(LegacySettings.InterfaceModeKey);

        var reloaded = Create();
        Assert.Null(await reloaded.ReadSettingAsync<string>(LegacySettings.InterfaceModeKey));
        Assert.Equal("yes", await reloaded.ReadSettingAsync<string>("Keep"));
        Assert.DoesNotContain(LegacySettings.InterfaceModeKey, _files.Read<Dictionary<string, object>>(Folder, "settings.json")!.Keys);
    }

    [Fact]
    public async Task RemoveSettingAsync_AMissingKey_DoesNotWriteTheFile()
    {
        var service = Create();

        await service.RemoveSettingAsync("Nope");

        Assert.Null(_files.Read<Dictionary<string, object>>(Folder, "settings.json"));
    }

    [Fact]
    public async Task LegacySettings_RemoveAsync_ClearsTheOldInterfaceMode()
    {
        var settings = new FakeLocalSettingsService();
        await settings.SaveSettingAsync(LegacySettings.InterfaceModeKey, 1);
        await settings.SaveSettingAsync("Other", 2);

        await LegacySettings.RemoveAsync(settings);

        Assert.False(settings.Contains(LegacySettings.InterfaceModeKey));
        Assert.True(settings.Contains("Other"));
    }
}

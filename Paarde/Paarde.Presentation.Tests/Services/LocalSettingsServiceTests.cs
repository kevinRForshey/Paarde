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

    private LocalSettingsService Create(bool reopenLastProject = false) =>
        new(_files, Options.Create(new LocalSettingsOptions { ApplicationDataFolder = Folder, LocalSettingsFile = "settings.json", ReopenLastProject = reopenLastProject }));

    // The app starts with no project (and so no spec) open.
    [Fact]
    public async Task ANewSession_StartsWithNoProject_ButKeepsOtherSettings()
    {
        var previous = Create();
        await previous.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, "/work/project");
        await previous.SaveSettingAsync("Keep", "yes");
        Assert.Equal("/work/project", await previous.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory));

        var next = Create();

        Assert.Null(await next.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory));
        Assert.Equal("yes", await next.ReadSettingAsync<string>("Keep"));
    }

    [Fact]
    public async Task ReopenLastProject_KeepsTheSavedProject()
    {
        await Create().SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, "/work/project");

        Assert.Equal("/work/project", await Create(reopenLastProject: true).ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory));
    }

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

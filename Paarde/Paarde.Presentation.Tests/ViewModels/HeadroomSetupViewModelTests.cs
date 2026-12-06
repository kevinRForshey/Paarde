using Paarde.Core.Models;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.ViewModels;

// specs/headroom-setup-flow R1/R3.
public class HeadroomSetupViewModelTests
{
    private readonly FakeHeadroomService _headroomService = new();
    private readonly FakeHeadroomProxyManager _proxyManager = new();
    private readonly FakeLocalSettingsService _localSettingsService = new();
    private readonly HeadroomStatusStore _statusStore = new();

    private HeadroomSetupViewModel CreateSut() => new(_headroomService, _proxyManager, _localSettingsService, _statusStore);

    [Fact]
    public async Task OpenAsync_EverythingInPlace_ShowsEachStepDoneAndNoActions()
    {
        await _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, "/repo");
        _headroomService.ProxyReadyResult = true;
        var sut = CreateSut();

        await sut.OpenAsync();

        Assert.True(sut.IsOpen);
        Assert.Contains("0.45.0", sut.CliStatusText);
        Assert.True(sut.IsProxyReady);
        Assert.True(sut.IsProjectWired);
        Assert.False(sut.CanInstallCli);
        Assert.False(sut.CanStartProxy);
        Assert.False(sut.CanWireProject);
        Assert.Equal(NotificationSeverity.Success, sut.SummarySeverity);
        Assert.Equal(sut.SummaryMessage, _statusStore.Message);
    }

    [Fact]
    public async Task OpenAsync_NoUv_CannotInstallAndPointsAtUv()
    {
        _headroomService.IsUvAvailableResult = false;
        _headroomService.IsInstalledResult = false;
        var sut = CreateSut();

        await sut.OpenAsync();

        Assert.False(sut.CanInstallCli);
        Assert.Contains(HeadroomSetupViewModel.UvInstallUrl, sut.UvStatusText);
        Assert.Equal(NotificationSeverity.Warning, sut.SummarySeverity);
    }

    [Fact]
    public async Task InstallCli_Succeeds_RefreshesToInstalled()
    {
        _headroomService.IsInstalledResult = false;
        var sut = CreateSut();
        await sut.OpenAsync();
        Assert.True(sut.CanInstallCli);

        _headroomService.InstallResult = new CommandResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        _headroomService.IsInstalledResult = true; // what a real install changes
        await sut.InstallCliCommand.ExecuteAsync(null);

        Assert.Equal(1, _headroomService.InstallCallCount);
        Assert.True(sut.IsCliInstalled);
        Assert.Equal(string.Empty, sut.LastError);
    }

    [Fact]
    public async Task InstallCli_Fails_ShowsTheErrorOutput()
    {
        _headroomService.IsInstalledResult = false;
        _headroomService.InstallResult = new CommandResult(1, string.Empty, "network unreachable", TimeSpan.Zero);
        var sut = CreateSut();
        await sut.OpenAsync();

        await sut.InstallCliCommand.ExecuteAsync(null);

        Assert.Contains("network unreachable", sut.LastError);
        Assert.False(sut.IsCliInstalled);
    }

    [Fact]
    public async Task StartProxy_UsesTheProxyManagerAndRefreshes()
    {
        var sut = CreateSut();
        await sut.OpenAsync();
        Assert.True(sut.CanStartProxy);
        _proxyManager.OnEnsureRunning = () => _headroomService.ProxyReadyResult = true;

        await sut.StartProxyCommand.ExecuteAsync(null);

        Assert.Equal(1, _proxyManager.EnsureRunningCallCount);
        Assert.True(sut.IsProxyReady);
    }

    [Fact]
    public async Task StartProxy_Fails_ShowsTheReason()
    {
        _proxyManager.ErrorToReturn = "port in use";
        var sut = CreateSut();
        await sut.OpenAsync();

        await sut.StartProxyCommand.ExecuteAsync(null);

        Assert.Equal("port in use", sut.LastError);
    }

    [Fact]
    public async Task WireProject_RunsInitClaudeForTheOpenProject()
    {
        await _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, "/repo");
        _headroomService.IsProjectWiredResult = false;
        var sut = CreateSut();
        await sut.OpenAsync();
        Assert.True(sut.CanWireProject);

        await sut.WireProjectCommand.ExecuteAsync(null);

        Assert.Equal(["/repo"], _headroomService.InitClaudeProjectPaths);
    }

    [Fact]
    public async Task NoProjectOpen_CannotWire()
    {
        var sut = CreateSut();

        await sut.OpenAsync();

        Assert.False(sut.CanWireProject);
        Assert.Contains("Open a project", sut.WiringStatusText);
    }

    [Fact]
    public async Task RouteAllPrompts_IsLoadedAndPersisted()
    {
        await _localSettingsService.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, true);
        var sut = CreateSut();
        await sut.OpenAsync();
        Assert.True(sut.RouteAllPrompts);

        sut.RouteAllPrompts = false;

        Assert.False(await _localSettingsService.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts));
    }

    [Fact]
    public async Task RouteAllPrompts_OnWithoutHeadroomInstalled_SummaryIsAnError()
    {
        _headroomService.IsInstalledResult = false;
        var sut = CreateSut();
        await sut.OpenAsync();

        sut.RouteAllPrompts = true;

        Assert.Equal(NotificationSeverity.Error, sut.SummarySeverity);
    }
}

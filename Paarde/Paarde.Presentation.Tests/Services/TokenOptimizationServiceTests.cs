using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// specs/token-optimization R2-R4.
public class TokenOptimizationServiceTests : IDisposable
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeHeadroomService _headroom = new();
    private readonly FakeHeadroomProxyManager _proxy = new();
    private readonly FakeRtkService _rtk = new();
    private readonly FakeContextExclusionService _exclusions = new();
    private readonly FakeProjectTypeDetector _projectTypes = new();
    private readonly string _project = Directory.CreateTempSubdirectory("PaardeTokenTests_").FullName;
    private readonly TokenOptimizationService _sut;

    public TokenOptimizationServiceTests()
    {
        _sut = new TokenOptimizationService(_settings, _headroom, _proxy, _rtk, _exclusions, _projectTypes);
    }

    public void Dispose() => Directory.Delete(_project, recursive: true);

    [Fact]
    public async Task Headroom_InstallsWhenMissing_TurnsRoutingOn_AndStartsTheProxy()
    {
        _headroom.IsInstalledResult = false;
        _headroom.OnInstall = () => _headroom.IsInstalledResult = true;

        var outcome = await _sut.EnableAsync(TokenOptimizer.Headroom, null);

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.Equal(1, _headroom.InstallCallCount);
        Assert.Equal(1, _proxy.EnsureRunningCallCount);
        Assert.True(await _settings.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts));
    }

    [Fact]
    public async Task Headroom_WithoutUv_FailsAndChangesNothing()
    {
        _headroom.IsInstalledResult = false;
        _headroom.IsUvAvailableResult = false;

        var outcome = await _sut.EnableAsync(TokenOptimizer.Headroom, null);

        Assert.False(outcome.Succeeded);
        Assert.Contains("uv", outcome.Message);
        Assert.False(_settings.Contains(HeadroomSettingsKeys.RouteAllPrompts));
    }

    [Fact]
    public async Task Headroom_WhenTheProxyWontStart_TurnsRoutingBackOff()
    {
        _proxy.ErrorToReturn = "proxy down";

        var outcome = await _sut.EnableAsync(TokenOptimizer.Headroom, null);

        Assert.False(outcome.Succeeded);
        Assert.Equal("proxy down", outcome.Message);
        Assert.False(await _settings.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts));
    }

    [Fact]
    public async Task Headroom_Off_TurnsRoutingOff()
    {
        await _settings.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, true);

        await _sut.DisableAsync(TokenOptimizer.Headroom);

        Assert.False(await _settings.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts));
    }

    [Fact]
    public async Task Rtk_InstallsAndConfigures_ThenOffRemovesWhatPaardeAdded()
    {
        _rtk.Installed = false;

        Assert.True((await _sut.EnableAsync(TokenOptimizer.Rtk, null)).Succeeded);
        Assert.Equal(["install", "configure"], _rtk.Calls);
        Assert.True(await _settings.ReadSettingAsync<bool?>(TokenOptimizationSettingsKeys.RtkConfiguredByPaarde));

        Assert.True((await _sut.DisableAsync(TokenOptimizer.Rtk)).Succeeded);
        Assert.Equal(["install", "configure", "remove"], _rtk.Calls);
    }

    [Fact]
    public async Task Rtk_AlreadyConfiguredByTheUser_IsLeftInPlaceWhenTurnedOff()
    {
        _rtk.Configured = true;

        await _sut.EnableAsync(TokenOptimizer.Rtk, null);
        var off = await _sut.DisableAsync(TokenOptimizer.Rtk);

        Assert.Empty(_rtk.Calls);
        Assert.Contains("your own", off.Message);
        Assert.True(_rtk.Configured);
    }

    [Fact]
    public async Task Rtk_InstallFailure_IsReported()
    {
        _rtk.Installed = false;
        _rtk.InstallResult = new CommandResult(1, string.Empty, "network down", TimeSpan.Zero);

        var outcome = await _sut.EnableAsync(TokenOptimizer.Rtk, null);

        Assert.False(outcome.Succeeded);
        Assert.Contains("network down", outcome.Message);
        Assert.DoesNotContain("configure", _rtk.Calls);
    }

    [Fact]
    public async Task Exclusions_UseTheProjectsLanguages_AndOffRemovesOnlyWhatWasAdded()
    {
        _projectTypes.LanguageRootsToReturn = new Dictionary<string, string> { ["csharp"] = _project };
        var key = Path.GetFullPath(_project);
        _exclusions.RulesByProject[key] = ["Read(./**/node_modules/**)"];

        var on = await _sut.EnableAsync(TokenOptimizer.ContextExclusions, _project);

        Assert.True(on.Succeeded, on.Message);
        Assert.Contains("bin/", on.Message);
        Assert.Equal(["Read(./**/node_modules/**)", "Read(./**/bin/**)"], _exclusions.RulesByProject[key]);

        await _sut.DisableAsync(TokenOptimizer.ContextExclusions);

        // node_modules was the user's own rule, so it stays.
        Assert.Equal(["Read(./**/node_modules/**)"], _exclusions.RulesByProject[key]);
    }

    [Fact]
    public async Task Exclusions_WithNoProject_SucceedWithoutWriting()
    {
        var outcome = await _sut.EnableAsync(TokenOptimizer.ContextExclusions, "");

        Assert.True(outcome.Succeeded);
        Assert.Empty(_exclusions.RulesByProject);
    }
}

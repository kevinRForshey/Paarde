using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// specs/headroom-setup-flow R3.
public class HeadroomRoutingRunnerTests
{
    private readonly FakeLocalSettingsService _localSettingsService = new();
    private readonly FakeHeadroomProxyManager _proxyManager = new();
    private readonly FakeLlmRunner _inner = new();

    private HeadroomRoutingRunner CreateSut() => new(_localSettingsService, _proxyManager, _inner);

    [Fact]
    public async Task RunPromptAsync_RoutingOff_PassesStraightThroughWithoutTouchingTheProxy()
    {
        var result = await CreateSut().RunPromptAsync("prompt");

        Assert.True(result.Success);
        Assert.Equal(1, _inner.CallCount);
        Assert.Equal(0, _proxyManager.EnsureRunningCallCount);
    }

    [Fact]
    public async Task RunPromptAsync_RoutingOn_EnsuresTheProxyThenRuns()
    {
        await _localSettingsService.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, true);

        var result = await CreateSut().RunPromptAsync("prompt", "/work");

        Assert.True(result.Success);
        Assert.Equal(1, _proxyManager.EnsureRunningCallCount);
        Assert.Equal("/work", _inner.LastWorkingDirectory);
    }

    [Fact]
    public async Task RunPromptAsync_RoutingOnButProxyUnavailable_FailsWithoutSendingThePrompt()
    {
        await _localSettingsService.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, true);
        _proxyManager.ErrorToReturn = "proxy is down";

        var result = await CreateSut().RunPromptAsync("prompt");

        Assert.False(result.Success);
        Assert.Equal("proxy is down", result.ErrorMessage);
        Assert.Equal(0, _inner.CallCount);
    }
}

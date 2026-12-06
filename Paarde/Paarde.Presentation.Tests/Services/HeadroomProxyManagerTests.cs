using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// specs/headroom-setup-flow R2.
public class HeadroomProxyManagerTests
{
    private readonly FakeHeadroomService _headroomService = new();

    private HeadroomProxyManager CreateSut(TimeSpan? timeout = null) =>
        new(_headroomService, timeout ?? TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1));

    [Fact]
    public async Task EnsureRunningAsync_AlreadyReady_DoesNotStartAnother()
    {
        _headroomService.ProxyReadyResult = true;

        Assert.Null(await CreateSut().EnsureRunningAsync());
        Assert.Equal(0, _headroomService.StartProxyCallCount);
    }

    [Fact]
    public async Task EnsureRunningAsync_Down_StartsItAndWaitsUntilReady()
    {
        foreach (var ready in new[] { false, false, false, false })
        {
            _headroomService.ProxyReadySequence.Enqueue(ready);
        }

        _headroomService.ProxyReadyResult = true;

        Assert.Null(await CreateSut().EnsureRunningAsync());
        Assert.Equal(1, _headroomService.StartProxyCallCount);
        Assert.Equal(0, _headroomService.StoppedProxyCount);
    }

    [Fact]
    public async Task EnsureRunningAsync_NeverBecomesReady_StopsTheProcessAndExplains()
    {
        var error = await CreateSut(TimeSpan.FromMilliseconds(30)).EnsureRunningAsync();

        Assert.NotNull(error);
        Assert.Contains("didn't become ready", error);
        Assert.Equal(1, _headroomService.StoppedProxyCount);
    }

    [Fact]
    public async Task EnsureRunningAsync_NotInstalled_FailsWithoutStarting()
    {
        _headroomService.IsInstalledResult = false;

        var error = await CreateSut().EnsureRunningAsync();

        Assert.Contains("isn't installed", error);
        Assert.Equal(0, _headroomService.StartProxyCallCount);
    }

    [Fact]
    public async Task EnsureRunningAsync_ProcessFailsToStart_Explains()
    {
        _headroomService.StartProxySucceeds = false;

        Assert.Contains("Couldn't start", await CreateSut().EnsureRunningAsync());
    }
}

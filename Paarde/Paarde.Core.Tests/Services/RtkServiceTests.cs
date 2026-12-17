using Paarde.Core.Services;
using Paarde.Core.Tests.Services.Fakes;

namespace Paarde.Core.Tests.Services;

// specs/token-optimization R3.
public class RtkServiceTests : IDisposable
{
    private readonly string _configDir = Directory.CreateTempSubdirectory("PaardeRtkTests_").FullName;
    private readonly FakeBuildTestRunner _runner = new();
    private readonly HashSet<string> _onPath = new(StringComparer.Ordinal) { "rtk" };

    public void Dispose()
    {
        try
        {
            Directory.Delete(_configDir, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder isn't a test failure.
        }
    }

    private RtkService Create(bool isWindows = false) =>
        new(_runner, _configDir, name => _onPath.Contains(name) ? "/bin/" + name : null, isWindows);

    [Fact]
    public async Task IsConfigured_FindsTheBashHook()
    {
        await File.WriteAllTextAsync(Path.Combine(_configDir, "settings.json"),
            """{ "hooks": { "PreToolUse": [ { "matcher": "Bash", "hooks": [ { "type": "command", "command": "rtk hook claude" } ] } ] } }""");

        Assert.True(await Create().IsConfiguredAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("""{ "hooks": { "PreToolUse": [ { "matcher": "Bash", "hooks": [ { "type": "command", "command": "other" } ] } ] } }""")]
    [InlineData("""{ "hooks": { "PreToolUse": "unexpected" } }""")]
    public async Task IsConfigured_IsFalseWithoutTheHook(string? content)
    {
        if (content is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(_configDir, "settings.json"), content);
        }

        Assert.False(await Create().IsConfiguredAsync());
    }

    [Fact]
    public async Task Configure_RunsGlobalInitNonInteractively()
    {
        await Create().ConfigureAsync();

        Assert.Equal("\"/bin/rtk\" init -g --agent claude --auto-patch --no-trust-filters", Assert.Single(_runner.Calls).Command);
    }

    [Fact]
    public async Task RemoveConfiguration_RunsUninstall()
    {
        await Create().RemoveConfigurationAsync();

        Assert.Equal("\"/bin/rtk\" init -g --uninstall", Assert.Single(_runner.Calls).Command);
    }

    [Fact]
    public async Task Configure_WithoutRtk_FailsWithoutRunningAnything()
    {
        _onPath.Clear();

        var result = await Create().ConfigureAsync();

        Assert.False(result.Succeeded);
        Assert.Empty(_runner.Calls);
    }

    [Theory]
    [InlineData(false, new[] { "brew", "curl" }, RtkService.BrewInstall)]
    [InlineData(false, new[] { "curl" }, RtkService.ScriptInstall)]
    [InlineData(true, new[] { "winget", "curl" }, RtkService.WingetInstall)]
    [InlineData(true, new[] { "curl" }, null)]
    [InlineData(false, new string[0], null)]
    public void InstallCommand_PicksTheDocumentedRoute(bool isWindows, string[] tools, string? expected)
    {
        _onPath.Clear();
        _onPath.UnionWith(tools);

        Assert.Equal(expected, Create(isWindows).InstallCommand);
    }

    [Fact]
    public async Task Install_WithNoInstaller_FailsWithAPointer()
    {
        _onPath.Clear();

        var result = await Create().InstallAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("github.com/rtk-ai/rtk", result.StandardError);
        Assert.Empty(_runner.Calls);
    }
}

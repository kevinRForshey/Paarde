using System.Runtime.InteropServices;

using Newtonsoft.Json.Linq;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Services;

// specs/token-optimization R3. Shells out through IBuildTestRunner like HeadroomService does, and
// leaves the settings merge to `rtk init` itself rather than hand-editing Claude Code's settings.
public class RtkService : IRtkService
{
    // The documented install routes (README, checked 2026-12-16). Paarde never builds RTK itself.
    internal const string WingetInstall = "winget install --id rtk-ai.rtk -e --accept-source-agreements --accept-package-agreements --disable-interactivity";
    internal const string BrewInstall = "brew install rtk";
    internal const string ScriptInstall = "curl -fsSL https://raw.githubusercontent.com/rtk-ai/rtk/refs/heads/master/install.sh | sh";

    // rtk 1.x writes "rtk hook claude"; 0.x wrote a ~/.claude/hooks/rtk-rewrite.sh script instead.
    private static readonly string[] HookMarkers = ["rtk hook claude", "rtk-rewrite.sh"];

    private readonly IBuildTestRunner _runner;
    private readonly string _claudeConfigDirectory;
    private readonly Func<string, string?> _resolve;
    private readonly bool _isWindows;

    public RtkService(IBuildTestRunner runner, string? claudeConfigDirectory = null, Func<string, string?>? resolveExecutable = null, bool? isWindows = null)
    {
        _runner = runner;
        _claudeConfigDirectory = claudeConfigDirectory ?? DefaultClaudeConfigDirectory();
        _resolve = resolveExecutable ?? ResolveExecutable;
        _isWindows = isWindows ?? RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    }

    public bool IsInstalled() => _resolve("rtk") is not null;

    public string? InstallCommand =>
        _isWindows
            ? (_resolve("winget") is not null ? WingetInstall : null)
            : _resolve("brew") is not null ? BrewInstall
            : _resolve("curl") is not null ? ScriptInstall
            : null;

    public async Task<bool> IsConfiguredAsync()
    {
        var settingsPath = Path.Combine(_claudeConfigDirectory, "settings.json");
        if (!File.Exists(settingsPath))
        {
            return false;
        }

        try
        {
            var root = JObject.Parse(await File.ReadAllTextAsync(settingsPath));
            return (root["hooks"]?["PreToolUse"] as JArray ?? [])
                .SelectMany(block => block["hooks"] as JArray ?? [])
                .Select(hook => hook["command"]?.Value<string>())
                .Any(command => command is not null && HookMarkers.Any(marker => command.Contains(marker, StringComparison.Ordinal)));
        }
        catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or IOException or UnauthorizedAccessException or InvalidCastException or InvalidOperationException)
        {
            return false;
        }
    }

    public Task<CommandResult> InstallAsync(CancellationToken cancellationToken = default)
    {
        var command = InstallCommand;
        return command is null
            ? Task.FromResult(new CommandResult(-1, string.Empty, NoInstallerMessage(), TimeSpan.Zero))
            : _runner.RunAsync(command, HomeDirectory(), cancellationToken);
    }

    public Task<CommandResult> ConfigureAsync(CancellationToken cancellationToken = default) =>
        RunRtkAsync("init -g --agent claude --auto-patch --no-trust-filters", cancellationToken);

    public Task<CommandResult> RemoveConfigurationAsync(CancellationToken cancellationToken = default) =>
        RunRtkAsync("init -g --uninstall", cancellationToken);

    private Task<CommandResult> RunRtkAsync(string arguments, CancellationToken cancellationToken)
    {
        var rtk = _resolve("rtk");
        return rtk is null
            ? Task.FromResult(new CommandResult(-1, string.Empty, "rtk isn't installed.", TimeSpan.Zero))
            : _runner.RunAsync($"\"{rtk}\" {arguments}", HomeDirectory(), cancellationToken);
    }

    private string NoInstallerMessage() => _isWindows
        ? "winget isn't available. Install RTK from https://github.com/rtk-ai/rtk/releases, then try again."
        : "Neither brew nor curl is available. Install RTK from https://github.com/rtk-ai/rtk, then try again.";

    // Claude Code reads CLAUDE_CONFIG_DIR when it's set, else ~/.claude.
    private static string DefaultClaudeConfigDirectory() =>
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } configured
            ? configured
            : Path.Combine(HomeDirectory(), ".claude");

    private static string HomeDirectory() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // PATH first, then the folders the installers above put `rtk` in: a desktop launch's PATH often
    // lacks them, and a fresh winget install isn't on this process's PATH until Paarde restarts.
    private static string? ResolveExecutable(string name)
    {
        var home = HomeDirectory();
        var fallbacks = new List<string>
        {
            Path.Combine(home, ".local", "bin"),
            Path.Combine(home, ".cargo", "bin"),
            "/opt/homebrew/bin",
            "/usr/local/bin",
        };
        if (Environment.GetEnvironmentVariable("LOCALAPPDATA") is { Length: > 0 } localAppData)
        {
            fallbacks.Add(Path.Combine(localAppData, "Microsoft", "WinGet", "Links"));
        }

        return ExecutablePathResolver.ResolveFullPath(name)
            ?? ExecutablePathResolver.ResolveFullPath(name, string.Join(Path.PathSeparator, fallbacks));
    }
}

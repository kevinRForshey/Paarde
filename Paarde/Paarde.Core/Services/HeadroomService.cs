using System.Diagnostics;

using Newtonsoft.Json.Linq;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Services;

// Implements IHeadroomService by shelling out to the `headroom` CLI through the existing
// IBuildTestRunner (the same ProcessStartInfo pattern ProcessCommandRunner/ClaudeCliRunner/
// GitStatusService already use), rather than hand-rolling another process-spawning path. Mirrors
// the logic already written, tested, and verified in the standalone headroom-check.sh/.ps1
// scripts (~/LinuxSetUpScripts) - this is the same checks, reimplemented as a native Paarde
// feature instead of a script someone has to know to run.
public class HeadroomService : IHeadroomService
{
    // Two distinct commands durably wire a project for Headroom routing (confirmed against the
    // real CLI, v0.37.0): `headroom init claude` writes a SessionStart+PreToolUse hook
    // "... init hook ensure --profile <random-per-project> --marker headroom-init-claude", while
    // `headroom wrap claude` additionally installs a lighter SessionStart-only self-heal hook
    // "... wrap selfheal --marker headroom-wrap-selfheal" (per `headroom wrap selfheal --help`:
    // "Installed SessionStart-only hook by `wrap claude`") that just recovers a stale
    // ANTHROPIC_BASE_URL if the proxy died. Either marker means the project already has some
    // form of Headroom session wiring - a project (like this one) wired only via `wrap claude`
    // must not be reported as unwired just because it lacks the `init claude` marker.
    private const string InitClaudeMarker = "--marker headroom-init-claude";
    private const string WrapSelfhealMarker = "--marker headroom-wrap-selfheal";
    private const string HeadroomPackageSpec = "headroom-ai[all]";

    // pip --user and `uv tool install` both default to putting shims here on every platform
    // (uv documents this as a deliberate cross-platform default). A GUI app launched from a
    // desktop entry/launcher often inherits a minimal PATH that never includes this directory
    // even though an interactive shell's PATH does, so IsInstalled()/IsUvAvailable() and the
    // commands actually run below all need to fall back to checking it explicitly.
    private static readonly string LocalBinFallbackDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin");

    // Short: /readyz is a local call, and a closed port should fail fast rather than stall a run.
    private static readonly HttpClient ProbeHttpClient = new() { Timeout = TimeSpan.FromSeconds(3) };

    private readonly IBuildTestRunner _buildTestRunner;
    private readonly HttpClient _httpClient;

    public HeadroomService(IBuildTestRunner buildTestRunner, HttpClient? httpClient = null)
    {
        _buildTestRunner = buildTestRunner;
        _httpClient = httpClient ?? ProbeHttpClient;
    }

    public bool IsInstalled() => ResolveExecutable("headroom") is not null;

    public bool IsUvAvailable() => ResolveExecutable("uv") is not null;

    public async Task<HeadroomHealthResult> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var headroom = ResolveExecutable("headroom") ?? "headroom";
        var result = await _buildTestRunner.RunAsync($"\"{headroom}\" doctor --json", Environment.CurrentDirectory, cancellationToken);

        return TryParseDoctorJson(result.StandardOutput, out var health) ? health : new HeadroomHealthResult(null, []);
    }

    public async Task<bool> IsProjectWiredAsync(string projectPath)
    {
        var localSettingsPath = Path.Combine(projectPath, ".claude", "settings.local.json");
        var sharedSettingsPath = Path.Combine(projectPath, ".claude", "settings.json");

        return await IsWiredAsync(localSettingsPath) || await IsWiredAsync(sharedSettingsPath);
    }

    public Task<CommandResult> InstallAsync(CancellationToken cancellationToken = default)
    {
        var uv = ResolveExecutable("uv") ?? "uv";

        return _buildTestRunner.RunAsync($"\"{uv}\" tool install \"{HeadroomPackageSpec}\"", Environment.CurrentDirectory, cancellationToken);
    }

    public Task<CommandResult> RunInitClaudeAsync(string projectPath, CancellationToken cancellationToken = default)
    {
        var headroom = ResolveExecutable("headroom") ?? "headroom";

        return _buildTestRunner.RunAsync($"\"{headroom}\" init claude", projectPath, cancellationToken);
    }

    public async Task<string?> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var headroom = ResolveExecutable("headroom");
        if (headroom is null)
        {
            return null;
        }

        var result = await _buildTestRunner.RunAsync($"\"{headroom}\" --version", Environment.CurrentDirectory, cancellationToken);

        return result.Succeeded ? ParseVersion(result.StandardOutput) : null;
    }

    // "headroom, version 0.45.0" -> "0.45.0".
    internal static string? ParseVersion(string output)
    {
        var match = System.Text.RegularExpressions.Regex.Match(output, @"version\s+(\S+)");

        return match.Success ? match.Groups[1].Value : null;
    }

    public async Task<bool> IsProxyReadyAsync(int port, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(HeadroomDefaults.ProxyBaseUrl(port) + "/readyz", cancellationToken);

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    public IDisposable? StartProxy(int port)
    {
        var headroom = ResolveExecutable("headroom");
        if (headroom is null)
        {
            return null;
        }

        // Output isn't redirected: a pipe nobody drains would eventually block the proxy, and the
        // proxy outliving a closed pipe would hit EPIPE. It inherits Paarde's own stdout instead.
        var startInfo = new ProcessStartInfo
        {
            FileName = headroom,
            ArgumentList = { "proxy", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        try
        {
            var process = Process.Start(startInfo);

            return process is null ? null : new ProxyProcessHandle(process);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed class ProxyProcessHandle(Process process) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }

            process.Dispose();
        }
    }

    // Checks the real PATH first, then LocalBinFallbackDirectory, so detection and the commands
    // built from this match what's actually on disk even when the process's inherited PATH is
    // missing ~/.local/bin (the common GUI-launcher case this method exists to work around).
    private static string? ResolveExecutable(string name)
    {
        var onPath = ExecutablePathResolver.ResolveFullPath(name);

        return onPath ?? ExecutablePathResolver.ResolveFullPath(name, LocalBinFallbackDirectory);
    }

    // Never throws: a missing file, a directory that doesn't exist, or malformed JSON all just
    // mean "not wired" - same fail-closed-to-false posture as the bash/PowerShell scripts'
    // is_durably_wired/Test-DurablyWired.
    private static async Task<bool> IsWiredAsync(string settingsFilePath)
    {
        if (!File.Exists(settingsFilePath))
        {
            return false;
        }

        try
        {
            var json = await File.ReadAllTextAsync(settingsFilePath);
            var root = JObject.Parse(json);
            var sessionStartBlocks = root["hooks"]?["SessionStart"] as JArray;

            if (sessionStartBlocks is null)
            {
                return false;
            }

            return sessionStartBlocks
                .SelectMany(block => block["hooks"] as JArray ?? [])
                .Any(hook =>
                {
                    var command = hook["command"]?.Value<string>();
                    return command is not null &&
                        (command.Contains(InitClaudeMarker, StringComparison.Ordinal) ||
                         command.Contains(WrapSelfhealMarker, StringComparison.Ordinal));
                });
        }
        catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or IOException)
        {
            return false;
        }
    }

    // Never throws: unparseable or missing JSON comes back as a false return, which
    // CheckHealthAsync maps to HeadroomHealthResult.ExitCode == null (IsDown == true) - the same
    // fallback headroom-check.sh/.ps1 use when `headroom doctor --json` produces no usable output.
    private static bool TryParseDoctorJson(string cliOutput, out HeadroomHealthResult result)
    {
        result = new HeadroomHealthResult(null, []);

        if (string.IsNullOrWhiteSpace(cliOutput))
        {
            return false;
        }

        try
        {
            var root = JObject.Parse(cliOutput);
            var exitCode = root["exit_code"]?.Value<int>();
            var checks = (root["checks"] as JArray ?? [])
                .Select(check => new HeadroomCheckItem(
                    check["name"]?.Value<string>() ?? string.Empty,
                    check["status"]?.Value<string>() ?? string.Empty,
                    check["summary"]?.Value<string>() ?? string.Empty,
                    check["hint"]?.Value<string>()))
                .ToList();

            result = new HeadroomHealthResult(exitCode, checks);
            return true;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return false;
        }
    }
}

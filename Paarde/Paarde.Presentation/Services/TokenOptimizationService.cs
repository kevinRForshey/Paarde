using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/token-optimization R2-R4. Headroom reuses the existing integration (install via uv, the
// "Route all prompts through Headroom" setting, the proxy manager); RTK and the context exclusions
// go through their Core services. Ticking the box is the consent to install (R1.3), so there's
// no second confirmation dialog here, unlike HeadroomCoordinator's startup check.
public class TokenOptimizationService : ITokenOptimizationService
{
    private readonly ILocalSettingsService _settings;
    private readonly IHeadroomService _headroom;
    private readonly IHeadroomProxyManager _proxy;
    private readonly IRtkService _rtk;
    private readonly IContextExclusionService _exclusions;
    private readonly IProjectTypeDetector _projectTypes;

    public TokenOptimizationService(
        ILocalSettingsService settings,
        IHeadroomService headroom,
        IHeadroomProxyManager proxy,
        IRtkService rtk,
        IContextExclusionService exclusions,
        IProjectTypeDetector projectTypes)
    {
        _settings = settings;
        _headroom = headroom;
        _proxy = proxy;
        _rtk = rtk;
        _exclusions = exclusions;
        _projectTypes = projectTypes;
    }

    public Task<TokenOptimizerOutcome> EnableAsync(TokenOptimizer optimizer, string? projectPath, CancellationToken cancellationToken = default) => optimizer switch
    {
        TokenOptimizer.Headroom => EnableHeadroomAsync(cancellationToken),
        TokenOptimizer.Rtk => EnableRtkAsync(cancellationToken),
        TokenOptimizer.ContextExclusions => EnableExclusionsAsync(projectPath),
        _ => throw new ArgumentOutOfRangeException(nameof(optimizer)),
    };

    public Task<TokenOptimizerOutcome> DisableAsync(TokenOptimizer optimizer, CancellationToken cancellationToken = default) => optimizer switch
    {
        TokenOptimizer.Headroom => DisableHeadroomAsync(),
        TokenOptimizer.Rtk => DisableRtkAsync(cancellationToken),
        TokenOptimizer.ContextExclusions => DisableExclusionsAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(optimizer)),
    };

    // R2: install with uv if needed, turn routing on, and make sure the proxy answers. If it
    // doesn't, routing goes back off so prompts keep working (they'd otherwise all fail, R3.3 of
    // specs/headroom-setup-flow).
    private async Task<TokenOptimizerOutcome> EnableHeadroomAsync(CancellationToken cancellationToken)
    {
        if (!_headroom.IsInstalled())
        {
            if (!_headroom.IsUvAvailable())
            {
                return Fail("Headroom needs uv to install. Install uv (docs.astral.sh/uv), then try again.");
            }

            var install = await _headroom.InstallAsync(cancellationToken);
            if (!install.Succeeded || !_headroom.IsInstalled())
            {
                return Fail(InstallFailure("Headroom", "headroom", install));
            }
        }

        await _settings.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, true);
        var proxyError = await _proxy.EnsureRunningAsync(cancellationToken);
        if (proxyError is not null)
        {
            await _settings.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, false);
            return Fail(proxyError);
        }

        return Ok("Prompts go through the Headroom proxy.");
    }

    private async Task<TokenOptimizerOutcome> DisableHeadroomAsync()
    {
        await _settings.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, false);
        return Ok("Prompts go straight to Claude.");
    }

    // R3: install if needed, then add the global hook unless it's already there.
    private async Task<TokenOptimizerOutcome> EnableRtkAsync(CancellationToken cancellationToken)
    {
        if (!_rtk.IsInstalled())
        {
            var install = await _rtk.InstallAsync(cancellationToken);
            if (!install.Succeeded || !_rtk.IsInstalled())
            {
                return Fail(InstallFailure("RTK", "rtk", install));
            }
        }

        if (await _rtk.IsConfiguredAsync())
        {
            return Ok("RTK's hook is set up for Claude Code.");
        }

        var configure = await _rtk.ConfigureAsync(cancellationToken);
        if (!configure.Succeeded || !await _rtk.IsConfiguredAsync())
        {
            return Fail($"Couldn't set up RTK's hook: {Describe(configure)}");
        }

        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.RtkConfiguredByPaarde, true);
        return Ok("Added RTK's hook to Claude Code.");
    }

    // R3.4: only undo a hook Paarde added.
    private async Task<TokenOptimizerOutcome> DisableRtkAsync(CancellationToken cancellationToken)
    {
        if (await _settings.ReadSettingAsync<bool?>(TokenOptimizationSettingsKeys.RtkConfiguredByPaarde) != true)
        {
            return Ok(await _rtk.IsConfiguredAsync()
                ? "Left your own RTK setup in place."
                : "RTK is off.");
        }

        var result = await _rtk.RemoveConfigurationAsync(cancellationToken);
        if (!result.Succeeded)
        {
            return Fail($"Couldn't remove RTK's hook: {Describe(result)}");
        }

        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.RtkConfiguredByPaarde, false);
        return Ok("Removed RTK's hook from Claude Code.");
    }

    // R4: per project. With no project open there's nothing to write yet; the view model applies it
    // when one opens (R4.3).
    private async Task<TokenOptimizerOutcome> EnableExclusionsAsync(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath) || !Directory.Exists(projectPath))
        {
            return Ok("Applies when you open a project.");
        }

        var rules = _exclusions.RulesFor(_projectTypes.DetectLanguageRoots(projectPath).Keys);
        IReadOnlyList<string> added;
        try
        {
            added = await _exclusions.AddAsync(projectPath, rules);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            return Fail($"Couldn't update .claude/settings.local.json: {ex.Message}");
        }

        var byProject = await ReadExclusionsAsync();
        var key = Path.GetFullPath(projectPath);
        byProject[key] = (byProject.TryGetValue(key, out var earlier) ? earlier : [])
            .Concat(added)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.ExclusionsAddedByProject, byProject);

        var folders = string.Join(", ", rules.Select(FolderOf));
        return Ok($"Claude skips {folders} in this project.");
    }

    // R4.4: removes the rules from every project Paarde added them to, not just the open one.
    private async Task<TokenOptimizerOutcome> DisableExclusionsAsync()
    {
        var byProject = await ReadExclusionsAsync();
        var failures = new List<string>();
        foreach (var (projectPath, rules) in byProject.ToList())
        {
            try
            {
                await _exclusions.RemoveAsync(projectPath, rules);
                byProject.Remove(projectPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
            {
                failures.Add($"{projectPath}: {ex.Message}");
            }
        }

        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.ExclusionsAddedByProject, byProject);
        return failures.Count == 0
            ? Ok("Removed the folder exclusions Paarde added.")
            : Fail("Couldn't remove some exclusions: " + string.Join("; ", failures));
    }

    private async Task<Dictionary<string, string[]>> ReadExclusionsAsync() =>
        new(await _settings.ReadSettingAsync<Dictionary<string, string[]>>(TokenOptimizationSettingsKeys.ExclusionsAddedByProject) ?? [], StringComparer.Ordinal);

    // "Read(./**/obj/**)" -> "obj/".
    private static string FolderOf(string rule) =>
        rule.StartsWith("Read(./**/", StringComparison.Ordinal) && rule.EndsWith("/**)", StringComparison.Ordinal)
            ? rule["Read(./**/".Length..^"**)".Length]
            : rule;

    // An installer that exits 0 but leaves nothing Paarde can find usually put it on a PATH this
    // process doesn't have yet (winget, a new shell profile line).
    private static string InstallFailure(string name, string executable, CommandResult install) =>
        install.Succeeded
            ? $"{name} installed, but Paarde can't find `{executable}` yet. Restart Paarde and tick the box again."
            : $"Couldn't install {name}: {Describe(install)}";

    private static string Describe(CommandResult result)
    {
        var text = (string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError).Trim();
        if (text.Length == 0)
        {
            return $"exit code {result.ExitCode}.";
        }

        return text.Length <= 300 ? text : string.Concat(text.AsSpan(0, 300), "...");
    }

    private static TokenOptimizerOutcome Ok(string message) => new(true, message);

    private static TokenOptimizerOutcome Fail(string message) => new(false, message);
}

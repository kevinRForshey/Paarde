using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// The checks the Test step runs, read from Settings: the build command, the test command, then the
// additional checks. Shared by the Test step and Quick run (specs/quick-run R4.1) so both run the
// same commands.
public static class FlowCheckSettings
{
    public static async Task<IReadOnlyList<FlowCheck>> LoadAsync(ILocalSettingsService settings)
    {
        var checks = new List<FlowCheck>();
        var build = await settings.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand);
        if (!string.IsNullOrWhiteSpace(build))
        {
            checks.Add(new FlowCheck("Build", build.Trim()));
        }

        var test = await settings.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand);
        if (!string.IsNullOrWhiteSpace(test))
        {
            checks.Add(new FlowCheck("Tests", test.Trim()));
        }

        checks.AddRange(ParseAdditionalChecks(await settings.ReadSettingAsync<string>(FlowSettingsKeys.AdditionalChecks)));
        return checks;
    }

    public static async Task<TimeSpan> TimeoutAsync(ILocalSettingsService settings) =>
        TimeSpan.FromSeconds(Math.Max(1, await settings.ReadSettingAsync<int?>(FlowSettingsKeys.CheckTimeoutSeconds) ?? FlowSettingsKeys.DefaultCheckTimeoutSeconds));

    // "Name: command" or just "command", one per line; blank lines and # comments are skipped.
    public static IReadOnlyList<FlowCheck> ParseAdditionalChecks(string? text)
    {
        var checks = new List<FlowCheck>();
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf(": ", StringComparison.Ordinal);
            checks.Add(separator > 0 && separator <= 40
                ? new FlowCheck(line[..separator].Trim(), line[(separator + 2)..].Trim())
                : new FlowCheck(line, line));
        }

        return checks;
    }
}

using System.Text.Json;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Readiness;

// specs/ease-of-use R1.1 (Signed in row), design §1 open question settled in T11: Claude Code 2.x
// has `claude auth status`, which spends no tokens and prints JSON with "loggedIn". Older CLIs
// without it fall back to the best-effort checks: an API key in the environment, or the
// credentials file the CLI writes. Nothing personal from the status output (the email) is shown.
public sealed class SignedInProbe(
    IBuildTestRunner runner,
    Func<string, string?>? environment = null,
    string? homeDirectory = null,
    string? pathVariable = null) : IReadinessProbe
{
    public const string LoginCommand = "claude auth login";

    private readonly Func<string, string?> _environment = environment ?? Environment.GetEnvironmentVariable;

    public ReadinessCheckKind Kind => ReadinessCheckKind.SignedIn;

    public async Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken)
    {
        if (context.Runner != LlmRunnerKind.ClaudeCli)
        {
            return ReadinessResult.NotApplicable;
        }

        var path = ExecutablePathResolver.ResolveFullPath(context.CliExecutable, pathVariable);
        if (path is null)
        {
            return new(ReadinessState.Warning, "Install Claude Code first");
        }

        var result = await runner.RunAsync($"{ShellQuote.Executable(path)} auth status", context.ProjectFolder, cancellationToken);
        return ParseStatus(result) ?? Fallback();
    }

    // Null when the output isn't the status JSON (an older CLI without `auth status`).
    internal static ReadinessResult? ParseStatus(CommandResult result)
    {
        var text = result.StandardOutput;
        var start = text.IndexOf('{');
        if (start < 0)
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(text[start..]);
            if (!json.RootElement.TryGetProperty("loggedIn", out var loggedIn) || loggedIn.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            if (!loggedIn.GetBoolean())
            {
                return new(ReadinessState.Failed, "Not signed in", $"Run \"{LoginCommand}\" in a terminal.");
            }

            var method = json.RootElement.TryGetProperty("authMethod", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            return new(ReadinessState.Ok, method is { Length: > 0 } ? $"Signed in ({method})" : "Signed in");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private ReadinessResult Fallback()
    {
        if (!string.IsNullOrWhiteSpace(_environment("ANTHROPIC_API_KEY")))
        {
            return new(ReadinessState.Ok, "Using an API key");
        }

        var configDirectory = _environment("CLAUDE_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(configDirectory))
        {
            var home = homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            configDirectory = Path.Combine(home, ".claude");
        }

        return File.Exists(Path.Combine(configDirectory, ".credentials.json"))
            ? new(ReadinessState.Ok, "Signed in")
            : new(ReadinessState.Warning, "Paarde can't tell yet", $"If the first run fails, run \"{LoginCommand}\" in a terminal.");
    }
}

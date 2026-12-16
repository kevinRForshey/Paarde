using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Readiness;

// specs/ease-of-use R1.1 (Agent row): the Claude CLI is found and answers --version, or the
// Anthropic API runner has a key stored. No network call.
public sealed class AgentProbe(IBuildTestRunner runner, string? pathVariable = null) : IReadinessProbe
{
    public ReadinessCheckKind Kind => ReadinessCheckKind.Agent;

    public async Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken)
    {
        if (context.Runner == LlmRunnerKind.AnthropicApi)
        {
            return context.HasApiKey
                ? new(ReadinessState.Ok, "Anthropic API key stored")
                : new(ReadinessState.Failed, "No Anthropic API key stored", "Add one in Settings, or switch to Claude Code.");
        }

        var path = ExecutablePathResolver.ResolveFullPath(context.CliExecutable, pathVariable);
        if (path is null)
        {
            return new(ReadinessState.Failed, "Claude Code wasn't found", $"Paarde looked for \"{context.CliExecutable}\" on the PATH.");
        }

        var result = await runner.RunAsync($"{ShellQuote.Executable(path)} --version", context.ProjectFolder, cancellationToken);
        if (result.ExitCode != 0)
        {
            return new(ReadinessState.Failed, "Claude Code didn't start", FirstLine(result.StandardError) ?? FirstLine(result.StandardOutput));
        }

        var version = Version(result.StandardOutput);
        return new(ReadinessState.Ok, version is null ? "Claude Code found" : $"Claude Code {version} found", path);
    }

    // "2.1.332 (Claude Code)" → "2.1.332". Other output → null.
    internal static string? Version(string output)
    {
        var first = FirstLine(output);
        var token = first?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token is not null && token.Length > 0 && char.IsDigit(token[0]) ? token : null;
    }

    private static string? FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
}

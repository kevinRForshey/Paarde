using Paarde.Core.Models;

namespace Paarde.Core.Readiness;

// specs/ease-of-use R1: the Project step's "Ready to go" card, one row per check.
public enum ReadinessCheckKind
{
    Agent,
    SignedIn,
    Git,
    Checks,
}

public enum ReadinessState
{
    Checking,
    Ok,
    Warning,
    Failed,

    // The check doesn't apply to this setup (Signed in with the Anthropic API runner): no row.
    NotApplicable,
}

public sealed record ReadinessResult(ReadinessState State, string Status, string? Detail = null)
{
    public static ReadinessResult NotApplicable { get; } = new(ReadinessState.NotApplicable, string.Empty);
}

// What the probes need to know, read from settings by the caller so Core stays free of
// Presentation's settings keys. ConfiguredChecks / DetectedChecks are display text
// ("dotnet build · dotnet test"), null when there are none.
public sealed record ReadinessContext(
    string ProjectFolder,
    LlmRunnerKind Runner,
    string CliExecutable,
    bool HasApiKey,
    string? ConfiguredChecks,
    string? DetectedChecks);

// One per row. Spawns at most one process and spends no tokens (NFR-3). Doesn't handle the
// time limit itself: the caller cancels the token, and an OperationCanceledException comes back.
public interface IReadinessProbe
{
    ReadinessCheckKind Kind { get; }

    Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken);
}

internal static class ShellQuote
{
    // ProcessCommandRunner runs through sh -c / cmd /s /c, so a path with spaces needs quotes.
    public static string Executable(string path) => path.Contains(' ') ? $"\"{path}\"" : path;
}

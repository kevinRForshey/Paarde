namespace Paarde.Core.Readiness;

// specs/ease-of-use R1.1 (Checks row): the Test step's build and test commands. Configured, or
// detected from the project files; no process.
public sealed class ChecksProbe : IReadinessProbe
{
    public ReadinessCheckKind Kind => ReadinessCheckKind.Checks;

    public Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken) =>
        Task.FromResult(Check(context));

    private static ReadinessResult Check(ReadinessContext context)
    {
        if (!string.IsNullOrWhiteSpace(context.ConfiguredChecks))
        {
            return new(ReadinessState.Ok, $"Will run {context.ConfiguredChecks}");
        }

        if (!string.IsNullOrWhiteSpace(context.DetectedChecks))
        {
            return new(ReadinessState.Ok, $"Will run {context.DetectedChecks} (detected)");
        }

        return new(ReadinessState.Warning, "No build or test commands", "Set them so the Test step can check the agent's changes.");
    }
}

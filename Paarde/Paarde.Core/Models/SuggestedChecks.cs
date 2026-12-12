namespace Paarde.Core.Models;

// Build/test commands Paarde suggests for a project it recognizes (RunConfigurationDetector.DetectChecks).
public sealed record SuggestedChecks(string Label, string BuildCommand, string TestCommand)
{
    public string Display => string.Join("  ·  ", new[] { BuildCommand, TestCommand }.Where(c => c.Length > 0));
}

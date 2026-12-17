namespace Paarde.Presentation.Contracts.Services;

// specs/token-optimization R2: the optimizations the toolbar's "Save tokens" checkbox can turn on.
public enum TokenOptimizer
{
    Headroom,
    Rtk,
    ContextExclusions,
}

public sealed record TokenOptimizerOutcome(bool Succeeded, string Message);

// Installs, configures and removes each optimization. Every method reports a failure as an
// outcome rather than throwing (only cancellation propagates).
public interface ITokenOptimizationService
{
    // Installs what's missing, then configures it. projectPath is only used by ContextExclusions.
    Task<TokenOptimizerOutcome> EnableAsync(TokenOptimizer optimizer, string? projectPath, CancellationToken cancellationToken = default);

    // Undoes only what Paarde configured. Installed tools stay installed.
    Task<TokenOptimizerOutcome> DisableAsync(TokenOptimizer optimizer, CancellationToken cancellationToken = default);
}

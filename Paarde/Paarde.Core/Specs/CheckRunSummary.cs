namespace Paarde.Core.Specs;

// specs/spec-closed-loop R4.2, R4.3: the Test step's last check run as a whole, which Verify reads for
// "Tested" evidence. Passed means every check passed; a cancelled or stopped run didn't pass.
public sealed record CheckRunSummary(DateTimeOffset At, bool Passed, int PassedCount, int Total);

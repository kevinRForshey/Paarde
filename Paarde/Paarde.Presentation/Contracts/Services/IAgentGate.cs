namespace Paarde.Presentation.Contracts.Services;

// specs/ease-of-use R1.4: whether the agent can be reached. While the Agent ready check is ✕, the
// flow's agent actions (draft, build, quick run) are off and say why. Everything else stays usable.
public interface IAgentGate
{
    bool IsBlocked { get; }

    string? Reason { get; }

    event EventHandler? Changed;
}

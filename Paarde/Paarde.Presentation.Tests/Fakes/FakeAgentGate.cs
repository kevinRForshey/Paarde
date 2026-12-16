using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeAgentGate : IAgentGate
{
    public bool IsBlocked => Reason is not null;

    public string? Reason { get; private set; }

    public event EventHandler? Changed;

    public void Block(string reason = "Fix the agent setup on the Project step.")
    {
        Reason = reason;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Unblock()
    {
        Reason = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

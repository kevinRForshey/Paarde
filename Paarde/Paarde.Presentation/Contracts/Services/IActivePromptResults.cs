using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Contracts.Services;

// specs/code-mode T5 (R5.10), design §4: the result store of the active mode's agent session, for the
// consumers that follow the mode (open-file diff gutters, the Explorer tree's change badges). It is an
// IPromptResultStore whose Files is one stable collection, so a consumer subscribes once: the active
// store's changes are forwarded, and a switch replaces the contents with a single Reset, then raises
// Switched. The spec pipeline keeps the plain IPromptResultStore (the Spec store), so it never sees
// a Code-mode result (R5.9).
public interface IActivePromptResults : IPromptResultStore
{
    WorkMode Mode { get; }

    // The store being forwarded: AgentSessions.Active.Results.
    IPromptResultStore Store { get; }

    // After a mode switch, once Files holds the new mode's proposals.
    event EventHandler? Switched;
}

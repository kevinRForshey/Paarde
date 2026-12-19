using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// specs/code-mode T4 (R5.8, R5.9), design §4. One agent session per work mode, both kept for the
// app's lifetime so neither loses its prompt, output or proposals on a switch. Active is the one
// the Agent panel shows (bound in T13).
public sealed class AgentSessions : ObservableObject
{
    private readonly IWorkModeService _workMode;

    public AgentSessions(AgentSessionFactory factory, IWorkModeService workMode)
    {
        _workMode = workMode;
        Spec = factory.CreateSpec();
        Code = factory.CreateCode();

        // ModeChanged fires synchronously and only on a real change; flipping one property keeps the
        // switch cheap (NFR-2).
        workMode.ModeChanged += (_, _) => OnPropertyChanged(nameof(Active));
    }

    public AgentSession Spec { get; }

    public AgentSession Code { get; }

    public AgentSession Active => For(_workMode.Current);

    public AgentSession For(WorkMode mode) => mode == WorkMode.Code ? Code : Spec;
}

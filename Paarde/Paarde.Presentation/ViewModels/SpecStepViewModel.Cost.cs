using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// specs/ease-of-use R6.3: what the agent cost for the spec in the picker, this app session.
public sealed partial class SpecStepViewModel
{
    private AgentCostLedger? _ledger;

    // "This spec: 3 agent runs · $0.12 · 12.3k in / 1.1k out"; empty before the first run.
    public string SpecCostText
    {
        get
        {
            var display = _ledger?.ForSpec(SelectedSpec?.Spec.TasksPath).Display ?? string.Empty;
            return display.Length == 0 ? string.Empty : $"This spec: {display}";
        }
    }

    private void WatchCost(AgentCostLedger? ledger)
    {
        _ledger = ledger;
        if (ledger is not null)
        {
            ledger.Changed += (_, _) => OnPropertyChanged(nameof(SpecCostText));
        }
    }
}

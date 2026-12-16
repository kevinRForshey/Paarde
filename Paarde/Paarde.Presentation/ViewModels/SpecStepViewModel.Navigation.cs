using Microsoft.Extensions.Logging;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels;

// Arriving on the Spec step: reread the specs, then select a phase another step asked for. Also
// the agent gate, which turns drafting on and off.
public sealed partial class SpecStepViewModel
{
    private bool _refreshing;
    private SpecPhase? _requestedPhase;

    // specs/passenger-style-shell R5.5: the selected phase, for "Spec › Tasks".
    public string? FlowLocation => ShowWorkspace ? Workspace?.SelectedPhase?.Title : null;

    partial void OnWorkspaceChanged(SpecWorkspaceViewModel? oldValue, SpecWorkspaceViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnWorkspaceSelectionChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnWorkspaceSelectionChanged;
        }

        OnPropertyChanged(nameof(FlowLocation));
    }

    private void OnWorkspaceSelectionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SpecWorkspaceViewModel.SelectedPhase))
        {
            OnPropertyChanged(nameof(FlowLocation));
        }
    }

    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            _refreshing = true;
            try
            {
                await RefreshAsync();
            }
            finally
            {
                _refreshing = false;
            }

            if (_requestedPhase is { } phase)
            {
                _requestedPhase = null;
                SelectPhase(phase);
            }
        }
        // Boundary: discovery reads every spec folder and file. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reading the specs failed.");
            DraftError = $"Couldn't read the specs: {ex.Message}";
        }
    }

    public void OnNavigatedFrom()
    {
    }

    // specs/ease-of-use R4.2: a blocked Build sent the user here to a phase. Navigating starts a
    // refresh that can replace the workspace, so the pick waits for it when one is running.
    private void ShowPhase(SpecPhase? phase)
    {
        if (phase is null)
        {
            return;
        }

        if (_refreshing)
        {
            _requestedPhase = phase;
            return;
        }

        SelectPhase(phase.Value);
    }

    private void SelectPhase(SpecPhase phase)
    {
        if (Workspace is { } ws && ws.VisiblePhases.FirstOrDefault(p => p.Phase == phase) is { } target)
        {
            ws.SelectedPhase = target;
        }
    }

    private IAgentGate? _agentGate;

    // specs/ease-of-use R1.4: while the agent can't be reached, drafting is off and the help line says why.
    private void WatchAgentGate(IAgentGate? gate)
    {
        _agentGate = gate;
        if (gate is null)
        {
            return;
        }

        gate.Changed += (_, _) =>
        {
            DraftSpecCommand.NotifyCanExecuteChanged();
            DraftRequirementsCommand.NotifyCanExecuteChanged();
            UpdatePrimary();
        };
    }
}

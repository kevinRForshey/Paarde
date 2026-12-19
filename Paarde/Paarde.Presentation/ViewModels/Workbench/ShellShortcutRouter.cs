using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/code-mode T10 (R1.4, R4.6): the commands behind the mode-aware shell gestures, kept here so
// they're testable. Alt+1…5 and Alt+0 only mean something in the flow, so in Code mode they switch
// to Spec mode first and then do what they do there. Ctrl+Shift+M toggles the mode.
public sealed class ShellShortcutRouter
{
    private readonly IWorkModeService _workMode;
    private readonly FlowRailViewModel _flowRail;
    private readonly WorkbenchLayoutViewModel _layout;

    public ShellShortcutRouter(IWorkModeService workMode, FlowRailViewModel flowRail, WorkbenchLayoutViewModel layout)
    {
        _workMode = workMode;
        _flowRail = flowRail;
        _layout = layout;
        ToggleWorkModeCommand = new RelayCommand(() => _workMode.Set(_workMode.IsCode ? WorkMode.Spec : WorkMode.Code));
        ShowFlowCommand = new RelayCommand(ShowFlow);
    }

    public IRelayCommand ToggleWorkModeCommand { get; }

    // Alt+0: in Spec mode it toggles the Flow window as before; from Code mode it opens it.
    public IRelayCommand ShowFlowCommand { get; }

    // Null for a gesture this router doesn't own.
    public ICommand? CommandFor(string commandId)
    {
        if (commandId == ShellShortcuts.ToggleWorkMode)
        {
            return ToggleWorkModeCommand;
        }

        if (commandId == ShellShortcuts.ToolWindow(ToolWindowCatalog.Flow))
        {
            return ShowFlowCommand;
        }

        for (var number = 1; number <= _flowRail.Steps.Count; number++)
        {
            if (commandId == ShellShortcuts.Step(number))
            {
                return StepCommand(_flowRail.Steps[number - 1]);
            }
        }

        return null;
    }

    // The step's own command, so a blocked step stays blocked as for a click; a blocked step
    // doesn't switch the mode either.
    private RelayCommand StepCommand(FlowRailStepViewModel step) => new(() =>
    {
        if (!step.GoCommand.CanExecute(null))
        {
            return;
        }

        _workMode.Set(WorkMode.Spec);
        step.GoCommand.Execute(null);
    });

    private void ShowFlow()
    {
        if (_workMode.IsCode)
        {
            _workMode.Set(WorkMode.Spec);
            _layout.Open(ToolWindowCatalog.Flow);
            return;
        }

        _layout.Toggle(ToolWindowCatalog.Flow);
    }
}

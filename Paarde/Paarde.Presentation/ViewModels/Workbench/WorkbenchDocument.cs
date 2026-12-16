using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R6: one centre tab.
public abstract partial class WorkbenchDocument : ObservableObject
{
    public abstract string Id { get; }

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string glyph = string.Empty;

    [ObservableProperty]
    private bool isDirty;

    public virtual bool CanClose => true;
}

// The current step's page (the existing navigation frame). Always the first tab and never closes
// (R6.1), so the wizard is one click away from any tab.
public sealed class StepDocument : WorkbenchDocument
{
    public const string StepId = "step";

    private readonly IFlowCoordinator _coordinator;

    public StepDocument(IFlowCoordinator coordinator)
    {
        _coordinator = coordinator;
        coordinator.StateChanged += (_, _) => Refresh();
        coordinator.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public override string Id => StepId;

    public override bool CanClose => false;

    private void Refresh()
    {
        var step = _coordinator.ActivePage?.FlowStep ?? _coordinator.CurrentStep;
        Title = _coordinator.CurrentStep == FlowStep.Done ? "Finished" : FlowNames.Step(step);
        Glyph = GlyphFor(step);
    }

    public static string GlyphFor(FlowStep step) => step switch
    {
        FlowStep.Folder => NavIcons.Folder,
        FlowStep.Spec => NavIcons.Specs,
        FlowStep.Implement => NavIcons.Build,
        FlowStep.Test => NavIcons.Test,
        FlowStep.Git => NavIcons.Git,
        _ => NavIcons.Flow,
    };
}

// A tools page (Settings, History, Terminal, …) opened as a tab instead of navigated to (R6.2).
public sealed class ToolPageDocument : WorkbenchDocument
{
    public ToolPageDocument(Type pageViewModel, string title, string glyph)
    {
        PageViewModel = pageViewModel;
        Title = title;
        Glyph = glyph;
    }

    public Type PageViewModel { get; }

    public override string Id => PageViewModel.FullName!;
}

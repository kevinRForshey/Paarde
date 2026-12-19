using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T6 (R1.2, R1.3, R1.5, R4.1, R6.2): the toolbar's Spec | Code switch.
public sealed class MainToolbarModeTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private MainToolbarViewModel Toolbar => _host.Get<MainToolbarViewModel>();

    [Fact]
    public void StartsInSpecMode_WithTheStepper()
    {
        var toolbar = Toolbar;

        Assert.Equal(WorkMode.Spec, toolbar.Mode);
        Assert.True(toolbar.IsSpecMode);
        Assert.Equal(toolbar.FlowRail.IsVisible, toolbar.ShowStepper);
        Assert.False(toolbar.ShowFileBreadcrumb);
    }

    [Fact]
    public void SetMode_SwitchesAndSwapsTheStepperForTheBreadcrumb()
    {
        var toolbar = Toolbar;
        var changes = new List<string?>();
        toolbar.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        toolbar.SetModeCommand.Execute(WorkMode.Code);

        Assert.True(toolbar.IsCodeMode);
        Assert.False(toolbar.ShowStepper);
        Assert.True(toolbar.ShowFileBreadcrumb);
        Assert.Contains(nameof(MainToolbarViewModel.IsCodeMode), changes);
        Assert.Contains(nameof(MainToolbarViewModel.ShowStepper), changes);
    }

    // R1.3: the active segment does nothing.
    [Fact]
    public void SetMode_ToTheActiveMode_RaisesNothing()
    {
        var toolbar = Toolbar;
        var changes = new List<string?>();
        toolbar.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        toolbar.SetModeCommand.Execute(WorkMode.Spec);

        Assert.Empty(changes);
    }

    [Fact]
    public void ToggleMode_Flips()
    {
        var toolbar = Toolbar;

        toolbar.ToggleModeCommand.Execute(null);
        Assert.True(toolbar.IsCodeMode);
        toolbar.ToggleModeCommand.Execute(null);
        Assert.True(toolbar.IsSpecMode);
    }

    [Fact]
    public void Tooltip_SaysWhatEachModeIsFor()
    {
        Assert.Contains("Spec: plan a feature", MainToolbarViewModel.ModeSwitchTooltip);
        Assert.Contains("Code: edit files directly", MainToolbarViewModel.ModeSwitchTooltip);
    }

    // R4.1: the project's name with no file open, the file's path with one.
    [Fact]
    public void FileBreadcrumb_FollowsTheSelectedFile()
    {
        var folder = _host.MakeProject("src/Program.cs");
        var toolbar = Toolbar;
        _host.Get<IWorkingDirectoryContext>().SetCurrent(folder);
        Assert.Equal(["proj"], toolbar.FileBreadcrumb);

        _host.Get<IWorkbenchDocuments>().OpenFile(Path.Combine(folder, "src", "Program.cs"));

        Assert.Equal(["proj", "src", "Program.cs"], toolbar.FileBreadcrumb);
    }

    // R6.2: a busy dot on Spec while its agent runs and Code mode is on.
    [Fact]
    public async Task SpecBusy_WhileTheSpecRunGoesOnInCodeMode()
    {
        var gate = new TaskCompletionSource();
        _host.Runner.BeforeReturn = () => gate.Task;
        var toolbar = Toolbar;
        var sessions = _host.Get<AgentSessions>();
        sessions.Spec.Prompt.PromptText = "build it";
        var run = sessions.Spec.Prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.False(toolbar.SpecBusy);
        toolbar.SetModeCommand.Execute(WorkMode.Code);
        Assert.True(toolbar.SpecBusy);

        gate.SetResult();
        await run;
        Assert.False(toolbar.SpecBusy);
    }
}

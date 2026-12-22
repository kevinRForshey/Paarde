using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T18 (R8, AC-9): Turn chat into a spec, over the real service graph.
public sealed class TurnIntoSpecTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task ChatAsync(string prompt, string? file = null)
    {
        var files = file is null ? "[]" : $$"""[{ "path": "{{file}}", "content": "class X {}", "steps": [] }]""";
        _host.Runner.ResultToReturn = new LlmRunResult { Success = true, Output = $$"""{"responseType": "development", "tutorial": "ok", "files": {{files}}}""" };
        var code = _host.Get<AgentSessions>().Code;
        code.Prompt.PromptText = prompt;
        await code.Prompt.RunPromptCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task AC9_TwoPromptsAndAnApply_FillTheDescribeCard_WithoutDrafting()
    {
        var folder = _host.MakeProject("Program.cs");
        _host.Get<IWorkingDirectoryContext>().SetCurrent(folder);
        var spec = _host.Get<SpecStepViewModel>();
        var panel = _host.Get<AssistantPanelViewModel>();
        var mode = _host.Get<IWorkModeService>();
        mode.Set(WorkMode.Code);
        Assert.False(panel.TurnIntoSpecCommand.CanExecute(null));

        await ChatAsync("Add a Foo class", "Foo.cs");
        await _host.Get<AgentSessions>().Code.Review.ApplySelectedCommand.ExecuteAsync(null);
        await ChatAsync("Rename it to Bar");
        Assert.True(panel.ShowTurnIntoSpec);
        Assert.True(panel.TurnIntoSpecCommand.CanExecute(null));

        var runs = _host.Runner.CallCount;
        await panel.TurnIntoSpecCommand.ExecuteAsync(null);

        Assert.False(mode.IsCode);
        Assert.True(spec.ShowDescribe);
        Assert.Equal("add-a-foo-class", spec.SpecName);
        Assert.Contains("- Add a Foo class\n- Rename it to Bar", spec.FeatureDescription);
        Assert.Contains("`Foo.cs`", spec.FeatureDescription);
        Assert.False(spec.IsDrafting);
        Assert.Equal(runs, _host.Runner.CallCount);

        // R8.4: the Code session is as it was.
        Assert.Equal(2, _host.Get<AgentSessions>().Code.Chat!.Prompts.Count);
    }

    // specs/code-mode T26: found in the manual pass. The flow was already on the Spec step, so
    // GoTo didn't navigate, and the file tab left in front in Code mode hid the describe card. Back to
    // spec (ShowPhase) had the same gap.
    [Fact]
    public async Task TurnIntoSpec_AndBackToSpec_BringTheStepTabForward_OverAFileTab()
    {
        var folder = _host.MakeProject("Program.cs");
        _host.Get<IWorkingDirectoryContext>().SetCurrent(folder);
        var documents = _host.Get<WorkbenchDocumentsViewModel>();
        var mode = _host.Get<IWorkModeService>();
        _host.Get<IFlowCoordinator>().GoTo(Paarde.Core.Flow.FlowStep.Spec);
        mode.Set(WorkMode.Code);
        await ChatAsync("Add a Foo class");
        documents.OpenFile(Path.Combine(folder, "Program.cs"));
        Assert.IsType<FileDocument>(documents.Selected);

        await _host.Get<AssistantPanelViewModel>().TurnIntoSpecCommand.ExecuteAsync(null);

        Assert.False(mode.IsCode);
        Assert.IsType<StepDocument>(documents.Selected);

        mode.Set(WorkMode.Code);
        documents.OpenFile(Path.Combine(folder, "Program.cs"));
        mode.Set(WorkMode.Spec);
        _host.Get<ISpecStepNavigator>().ShowPhase(null);

        Assert.IsType<StepDocument>(documents.Selected);
    }

    [Fact]
    public async Task ACardWithText_IsOnlyReplacedAfterAsking()
    {
        _host.Get<IWorkingDirectoryContext>().SetCurrent(_host.MakeProject("Program.cs"));
        var spec = _host.Get<SpecStepViewModel>();
        var panel = _host.Get<AssistantPanelViewModel>();
        spec.NewSpecCommand.Execute(null);
        spec.FeatureDescription = "My own idea";
        _host.Get<IWorkModeService>().Set(WorkMode.Code);
        await ChatAsync("Add a Foo class");

        _host.Dialogs.ConfirmResultToReturn = false;
        await panel.TurnIntoSpecCommand.ExecuteAsync(null);
        Assert.Equal("My own idea", spec.FeatureDescription);

        _host.Dialogs.ConfirmResultToReturn = true;
        await panel.TurnIntoSpecCommand.ExecuteAsync(null);
        Assert.StartsWith("What was asked:", spec.FeatureDescription);
    }

    [Fact]
    public void InSpecMode_ThePaletteDoesNotListIt()
    {
        var palette = _host.Get<CommandPaletteViewModel>();
        palette.Query = "spec";
        Assert.DoesNotContain(palette.Results, c => c.Name == "Turn chat into a spec");

        _host.Get<IWorkModeService>().Set(WorkMode.Code);
        palette.Query = "chat";
        var entry = Assert.Single(palette.Results, c => c.Name == "Turn chat into a spec");
        Assert.False(entry.IsEnabled);
    }
}

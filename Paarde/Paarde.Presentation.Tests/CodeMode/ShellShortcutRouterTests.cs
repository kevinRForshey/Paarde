using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T10 (R1.4, R4.6).
public sealed class ShellShortcutRouterTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private ShellShortcutRouter Router => _host.Get<ShellShortcutRouter>();

    private IWorkModeService Mode => _host.Get<IWorkModeService>();

    [Fact]
    public void CtrlShiftM_IsListed_AndDoesNotClash()
    {
        var toggle = Assert.Single(ShellShortcuts.All, s => s.CommandId == ShellShortcuts.ToggleWorkMode);
        Assert.Equal("Ctrl+Shift+M", toggle.Display);
        Assert.Single(ShellShortcuts.All, s => s.Key == toggle.Key && s.Modifiers == toggle.Modifiers);
    }

    [Fact]
    public void Toggle_FlipsTheMode()
    {
        var toggle = Router.CommandFor(ShellShortcuts.ToggleWorkMode)!;

        toggle.Execute(null);
        Assert.Equal(WorkMode.Code, Mode.Current);

        toggle.Execute(null);
        Assert.Equal(WorkMode.Spec, Mode.Current);
    }

    // R4.6: Alt+N in Code mode switches to Spec first, then goes to the step.
    [Fact]
    public void Step_FromCodeMode_SwitchesToSpecFirst()
    {
        Mode.Set(WorkMode.Code);

        Router.CommandFor(ShellShortcuts.Step(1))!.Execute(null);

        Assert.Equal(WorkMode.Spec, Mode.Current);
    }

    // A blocked step stays blocked, and the mode doesn't change for nothing.
    [Fact]
    public void BlockedStep_FromCodeMode_StaysInCode()
    {
        Mode.Set(WorkMode.Code);

        Router.CommandFor(ShellShortcuts.Step(5))!.Execute(null);

        Assert.Equal(WorkMode.Code, Mode.Current);
    }

    [Fact]
    public void Flow_FromCodeMode_SwitchesAndOpensIt()
    {
        var layout = _host.Get<WorkbenchLayoutViewModel>();
        Mode.Set(WorkMode.Code);

        Router.CommandFor(ShellShortcuts.ToolWindow(ToolWindowCatalog.Flow))!.Execute(null);

        Assert.Equal(WorkMode.Spec, Mode.Current);
        Assert.Equal(ToolWindowCatalog.Flow, layout.Left?.Id);
    }

    [Fact]
    public void OtherGestures_AreLeftToTheShell() =>
        Assert.Null(Router.CommandFor(ShellShortcuts.QuickOpen));

    // R1.4: the palette entry is titled for the mode it switches to.
    [Fact]
    public void PaletteEntry_TitleFlips()
    {
        var palette = _host.Get<CommandPaletteViewModel>();

        palette.OpenCommand.Execute(null);
        var entry = Assert.Single(palette.Results, r => r.Name.StartsWith("Switch to"));
        Assert.Equal("Switch to Code mode", entry.Name);

        entry.Execute();
        palette.OpenCommand.Execute(null);

        Assert.Equal(WorkMode.Code, Mode.Current);
        Assert.Contains(palette.Results, r => r.Name == "Switch to Spec mode");
    }
}

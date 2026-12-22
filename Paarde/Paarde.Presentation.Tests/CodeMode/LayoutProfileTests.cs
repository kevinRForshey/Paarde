using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T7 (R4.3, R4.4): a layout per mode.
public sealed class LayoutProfileTests
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly WorkModeService _mode;

    public LayoutProfileTests() => _mode = new WorkModeService(_settings);

    private WorkbenchLayoutViewModel Create() => new(_settings, _dispatcher, _ => new object(), workMode: _mode);

    [Fact]
    public void CodeMode_FirstTime_SeedsProjectAgentAndTerminal()
    {
        var sut = Create();

        _mode.Set(WorkMode.Code);

        Assert.Equal(ToolWindowCatalog.Project, sut.Left?.Id);
        Assert.Equal(ToolWindowCatalog.Assistant, sut.Right?.Id);
        Assert.Equal(ToolWindowCatalog.Terminal, sut.Bottom?.Id);
        Assert.False(sut.Find(ToolWindowCatalog.Flow)!.IsOpen);
    }

    [Fact]
    public void CodeMode_HidesFlowFromTheStrip()
    {
        var sut = Create();
        Assert.Contains(sut.LeftTop, w => w.Id == ToolWindowCatalog.Flow);

        _mode.Set(WorkMode.Code);

        Assert.DoesNotContain(sut.LeftTop, w => w.Id == ToolWindowCatalog.Flow);
        Assert.False(sut.IsAvailable(ToolWindowCatalog.Flow));
        Assert.True(sut.IsAvailable(ToolWindowCatalog.Project));
    }

    [Fact]
    public void SwitchingBack_RestoresTheSpecLayout_AndKeepsEachModesChanges()
    {
        var sut = Create();
        sut.Open(ToolWindowCatalog.Problems);
        sut.LeftWidth = 300;

        _mode.Set(WorkMode.Code);
        sut.Hide(ToolWindowSide.Right);
        sut.LeftWidth = 400;

        _mode.Set(WorkMode.Spec);
        Assert.Equal(ToolWindowCatalog.Flow, sut.Left?.Id);
        Assert.Equal(ToolWindowCatalog.Problems, sut.Bottom?.Id);
        Assert.Equal(300, sut.LeftWidth);

        _mode.Set(WorkMode.Code);
        Assert.Null(sut.Right);
        Assert.Equal(400, sut.LeftWidth);
    }

    // The Spec profile keeps the existing keys; Code's go under Layout.Shell.Code.*.
    [Fact]
    public async Task EachModeSavesUnderItsOwnKeys()
    {
        var sut = Create();
        _mode.Set(WorkMode.Code);
        await sut.SaveAsync();

        Assert.Equal(ToolWindowCatalog.Project, await _settings.ReadSettingAsync<string>("Layout.Shell.Code.Left"));
        Assert.Equal(ToolWindowCatalog.Flow, await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Left));
    }

    [Fact]
    public async Task ASavedCodeLayout_IsRestored()
    {
        await _settings.SaveSettingAsync("Layout.Shell.Code.Left", ToolWindowCatalog.Specs);
        await _settings.SaveSettingAsync("Layout.Shell.Code.Right", string.Empty);
        await _settings.SaveSettingAsync("Layout.Shell.Code.Bottom", string.Empty);
        var sut = Create();

        _mode.Set(WorkMode.Code);

        Assert.Equal(ToolWindowCatalog.Specs, sut.Left?.Id);
        Assert.Null(sut.Right);
        Assert.Null(sut.Bottom);
    }

    // R4.6: asking for Flow in Code mode goes back to Spec mode and opens it.
    [Fact]
    public void OpeningFlowInCodeMode_SwitchesToSpec()
    {
        var sut = Create();
        _mode.Set(WorkMode.Code);

        sut.Open(ToolWindowCatalog.Flow);

        Assert.Equal(WorkMode.Spec, _mode.Current);
        Assert.Equal(ToolWindowCatalog.Flow, sut.Left?.Id);
    }

    // Design §12: a switch during a splitter drag waits for the drag to end.
    [Fact]
    public void ASwitchMidDrag_WaitsForTheDrag()
    {
        var sut = Create();
        sut.BeginResize();

        _mode.Set(WorkMode.Code);
        Assert.Equal(ToolWindowCatalog.Flow, sut.Left?.Id);

        sut.LeftWidth = 350;
        sut.EndResize();
        Assert.Equal(ToolWindowCatalog.Project, sut.Left?.Id);

        _mode.Set(WorkMode.Spec);
        Assert.Equal(350, sut.LeftWidth);
    }

    // Started in Code mode (the folder's saved mode loaded before the layout).
    [Fact]
    public void StartingInCodeMode_ShowsTheCodeLayout()
    {
        _mode.Set(WorkMode.Code);

        var sut = Create();

        Assert.Equal(ToolWindowCatalog.Project, sut.Left?.Id);
        Assert.DoesNotContain(sut.LeftTop, w => w.Id == ToolWindowCatalog.Flow);
    }
}

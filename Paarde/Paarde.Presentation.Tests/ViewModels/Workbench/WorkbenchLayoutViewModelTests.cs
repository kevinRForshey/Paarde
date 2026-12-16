using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T2 (R2.3, R3.2, R3.3, R4.3, R4.4, R9.4).
public class WorkbenchLayoutViewModelTests
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();

    private WorkbenchLayoutViewModel Create() => new(_settings, _dispatcher, _ => new object());

    private FakeUiDispatcher.FakeUiTimer SaveTimer => Assert.Single(_dispatcher.CreatedTimers);

    [Fact]
    public void FirstStart_OpensFlowOnTheLeft_AndNothingElse()
    {
        var sut = Create();

        Assert.Equal(ToolWindowCatalog.Flow, sut.Left?.Id);
        Assert.True(sut.Find(ToolWindowCatalog.Flow)!.IsOpen);
        Assert.Null(sut.Right);
        Assert.Null(sut.Bottom);
    }

    [Fact]
    public void Open_ReplacesTheWindowOnTheSameSideOnly()
    {
        var sut = Create();
        sut.Open(ToolWindowCatalog.History);

        sut.Open(ToolWindowCatalog.Project);

        Assert.Equal(ToolWindowCatalog.Project, sut.Left?.Id);
        Assert.False(sut.Find(ToolWindowCatalog.Flow)!.IsOpen);
        Assert.Equal(ToolWindowCatalog.History, sut.Right?.Id);
    }

    [Fact]
    public void Toggle_OpensThenHides()
    {
        var sut = Create();

        sut.Toggle(ToolWindowCatalog.Terminal);
        Assert.Equal(ToolWindowCatalog.Terminal, sut.Bottom?.Id);

        sut.Find(ToolWindowCatalog.Terminal)!.ToggleCommand.Execute(null);
        Assert.Null(sut.Bottom);
        Assert.Equal(ToolWindowCatalog.Terminal, sut.LastBottomId);

        sut.ShowBottom();
        Assert.Equal(ToolWindowCatalog.Terminal, sut.Bottom?.Id);
    }

    [Fact]
    public void Sizes_AreClamped_AndTheBottomPanelFollowsTheWindow()
    {
        var sut = Create();

        sut.LeftWidth = 50;
        sut.RightWidth = 5000;
        Assert.Equal(WorkbenchLayoutViewModel.MinLeftWidth, sut.LeftWidth);
        Assert.Equal(WorkbenchLayoutViewModel.MaxRightWidth, sut.RightWidth);

        sut.BottomHeight = 500;
        sut.WindowHeight = 600;
        Assert.Equal(360, sut.BottomHeight);
    }

    [Fact]
    public async Task Changes_AreSavedOnce_AfterTheDelay()
    {
        var sut = Create();
        Assert.False(SaveTimer.IsRunning);

        sut.Open(ToolWindowCatalog.Project);
        sut.LeftWidth = 320;
        Assert.True(SaveTimer.IsRunning);

        // Only the first start's one-time migration has written so far.
        Assert.Equal(ToolWindowCatalog.Flow, await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Left));

        SaveTimer.Tick();

        Assert.False(SaveTimer.IsRunning);
        Assert.Equal(ToolWindowCatalog.Project, await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Left));
        Assert.Equal(320, await _settings.ReadSettingAsync<double?>(ShellLayoutSettingsKeys.LeftWidth));
    }

    [Fact]
    public async Task SavedLayout_IsRestored_IncludingAClosedLeftSide()
    {
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Left, string.Empty);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Right, ToolWindowCatalog.History);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Bottom, ToolWindowCatalog.Problems);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.BottomHeight, 300.0);

        var sut = Create();

        Assert.Null(sut.Left);
        Assert.Equal(ToolWindowCatalog.History, sut.Right?.Id);
        Assert.Equal(ToolWindowCatalog.Problems, sut.Bottom?.Id);
        Assert.Equal(300, sut.BottomHeight);
        Assert.False(SaveTimer.IsRunning);
    }

    [Fact]
    public async Task SavedIdOnTheWrongSide_LeavesThatSideClosed()
    {
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Left, ToolWindowCatalog.Terminal);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Bottom, "gone");

        var sut = Create();

        Assert.Null(sut.Left);
        Assert.Null(sut.Bottom);
    }

    [Fact]
    public async Task OldDockState_IsMigratedOnce()
    {
        await _settings.SaveSettingAsync(WorkbenchDockSettingsKeys.ActiveTab, "Terminal");
        await _settings.SaveSettingAsync(WorkbenchDockSettingsKeys.IsExpanded, true);

        var sut = Create();

        Assert.Equal(ToolWindowCatalog.Terminal, sut.Bottom?.Id);
        Assert.Equal(ToolWindowCatalog.Terminal, await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Bottom));

        // The new keys win from now on, whatever the old ones say.
        await _settings.SaveSettingAsync(WorkbenchDockSettingsKeys.ActiveTab, "Problems");
        sut.Hide(ToolWindowSide.Bottom);
        await sut.SaveAsync();

        var again = new WorkbenchLayoutViewModel(_settings, new FakeUiDispatcher(), _ => new object());
        Assert.Null(again.Bottom);
        Assert.Equal(ToolWindowCatalog.Terminal, again.LastBottomId);
    }
}

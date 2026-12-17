using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/token-optimization R1, R5.
public class TokenSaverViewModelTests
{
    private readonly FakeTokenOptimizationService _service = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly TokenSaverViewModel _sut;

    public TokenSaverViewModelTests()
    {
        _sut = new TokenSaverViewModel(_service, _settings, _workingDirectory);
    }

    private TokenOptimizerOptionViewModel Option(TokenOptimizer kind) => _sut.Options.Single(option => option.Kind == kind);

    [Fact]
    public async Task Loading_RestoresStateWithoutInstallingAnything()
    {
        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.Enabled, true);
        await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.SelectedOptimizers, new[] { "Rtk" });

        await _sut.LoadAsync();

        Assert.True(_sut.IsEnabled);
        Assert.False(Option(TokenOptimizer.Headroom).IsSelected);
        Assert.True(Option(TokenOptimizer.Rtk).IsSelected);
        Assert.Empty(_service.Calls);
    }

    [Fact]
    public async Task EverythingIsSelectedByDefault()
    {
        await _sut.LoadAsync();

        Assert.All(_sut.Options, option => Assert.True(option.IsSelected));
        Assert.False(_sut.IsEnabled);
    }

    [Fact]
    public async Task Ticking_EnablesEachSelectedOption_ForTheCurrentProject()
    {
        await _sut.LoadAsync();
        _workingDirectory.SetCurrent("/proj");
        Option(TokenOptimizer.Headroom).IsSelected = false;

        _sut.IsEnabled = true;
        await _sut.WhenIdleAsync();

        Assert.Equal(["on Rtk /proj", "on ContextExclusions /proj"], _service.Calls);
        Assert.True(await _settings.ReadSettingAsync<bool?>(TokenOptimizationSettingsKeys.Enabled));
        Assert.Equal(["Rtk", "ContextExclusions"], (await _settings.ReadSettingAsync<string[]>(TokenOptimizationSettingsKeys.SelectedOptimizers))!);
        Assert.Equal("Rtk on", Option(TokenOptimizer.Rtk).Status);
        Assert.False(_sut.IsBusy);
    }

    [Fact]
    public async Task Unticking_DisablesEachSelectedOption()
    {
        await _sut.LoadAsync();
        _sut.IsEnabled = true;
        await _sut.WhenIdleAsync();
        _service.Calls.Clear();

        _sut.IsEnabled = false;
        await _sut.WhenIdleAsync();

        Assert.Equal(["off Headroom", "off Rtk", "off ContextExclusions"], _service.Calls);
    }

    [Fact]
    public async Task ChangingAnOptionWhileOn_AppliesJustThatOption()
    {
        await _sut.LoadAsync();
        _sut.IsEnabled = true;
        await _sut.WhenIdleAsync();
        _service.Calls.Clear();

        Option(TokenOptimizer.Rtk).IsSelected = false;
        await _sut.WhenIdleAsync();

        Assert.Equal(["off Rtk"], _service.Calls);
    }

    [Fact]
    public async Task ChangingAnOptionWhileOff_OnlySavesTheSelection()
    {
        await _sut.LoadAsync();

        Option(TokenOptimizer.Rtk).IsSelected = false;
        await _sut.WhenIdleAsync();

        Assert.Empty(_service.Calls);
        Assert.Equal(["Headroom", "ContextExclusions"], (await _settings.ReadSettingAsync<string[]>(TokenOptimizationSettingsKeys.SelectedOptimizers))!);
    }

    [Fact]
    public async Task AFailure_IsShownOnTheOption_AndInTheSummary()
    {
        _service.Failing.Add(TokenOptimizer.Headroom);
        await _sut.LoadAsync();

        _sut.IsEnabled = true;
        await _sut.WhenIdleAsync();

        Assert.True(Option(TokenOptimizer.Headroom).IsFailed);
        Assert.Contains("1 of 3", _sut.Summary);
    }

    [Fact]
    public async Task OpeningAProjectWhileOn_AppliesTheExclusionsThere()
    {
        await _sut.LoadAsync();
        _sut.IsEnabled = true;
        await _sut.WhenIdleAsync();
        _service.Calls.Clear();

        _workingDirectory.SetCurrent("/other");
        await _sut.WhenIdleAsync();

        Assert.Equal(["on ContextExclusions /other"], _service.Calls);
    }
}

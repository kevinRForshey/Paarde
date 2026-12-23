using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/sdd-workflow T28/T29 (R9.1, R9.2): the How Paarde works card and the "Why this step?" text.
public class HowItWorksViewModelTests
{
    private readonly FakeLocalSettingsService _settings = new();

    [Fact]
    public async Task ShowsUntilTheFirstSpecIsFinished()
    {
        var sut = new HowItWorksViewModel(_settings);

        await sut.LoadAsync();
        Assert.True(sut.IsVisible);

        await _settings.SaveSettingAsync(FlowSettingsKeys.HasCompletedFirstSpec, true);
        await sut.LoadAsync();
        Assert.False(sut.IsVisible);
    }

    [Fact]
    public async Task Dismiss_HidesIt_AndHelpBringsItBack_EvenAfterTheFirstSpec()
    {
        await _settings.SaveSettingAsync(FlowSettingsKeys.HasCompletedFirstSpec, true);
        var sut = new HowItWorksViewModel(_settings);

        await sut.ShowAsync();
        await sut.LoadAsync();
        Assert.True(sut.IsVisible);

        await sut.DismissCommand.ExecuteAsync(null);
        Assert.False(sut.IsVisible);
        Assert.True(await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.HowItWorksDismissed));

        var reloaded = new HowItWorksViewModel(_settings);
        await reloaded.LoadAsync();
        Assert.False(reloaded.IsVisible);
    }

    // specs/code-mode T23 (R7.1): one line about Code mode that names the switch, and a link to it.
    [Fact]
    public void TryCodeMode_SwitchesToCodeMode()
    {
        var mode = new WorkModeService(_settings);
        var sut = new HowItWorksViewModel(_settings, mode);

        Assert.Contains("Spec | Code switch", HowItWorksViewModel.CodeModeLine, StringComparison.Ordinal);
        Assert.True(sut.CanTryCodeMode);
        sut.TryCodeModeCommand.Execute(null);

        Assert.True(mode.IsCode);
    }

    [Fact]
    public void TryCodeMode_IsHidden_WithoutTheModeService() =>
        Assert.False(new HowItWorksViewModel(_settings).CanTryCodeMode);

    [Fact]
    public void Lines_AreTheFiveStepsWithTheThreePhasesUnderSpec()
    {
        var sut = new HowItWorksViewModel(_settings);

        Assert.Equal(["Project", "Spec", "Requirements", "Design", "Tasks", "Build", "Test", "Save"], sut.Lines.Select(l => l.Title));
        Assert.Equal(["Requirements", "Design", "Tasks"], sut.Lines.Where(l => l.IsPhase).Select(l => l.Title));
    }

    [Theory]
    [InlineData(FlowStep.Folder)]
    [InlineData(FlowStep.Spec)]
    [InlineData(FlowStep.Implement)]
    [InlineData(FlowStep.Test)]
    [InlineData(FlowStep.Git)]
    [InlineData(FlowStep.Done)]
    public void Why_IsTwoSentencesAtMost(FlowStep step)
    {
        var why = FlowGuidance.Why(step);

        Assert.False(string.IsNullOrWhiteSpace(why));
        Assert.InRange(why.Count(c => c == '.'), 1, 2);
    }
}

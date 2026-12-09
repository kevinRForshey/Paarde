using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Tutorial;

using Paarde.Core.Services;

namespace Paarde.Presentation.Tests.ViewModels.Tutorial;

public sealed class ReviewStepNavigatorTests
{
    private readonly ReviewStepNavigator _sut = new();
    private readonly ProposedFileChangeViewModel _file = new("a.cs", "proposed")
    {
        Hunks = [new ProposedHunk("One", "e", "s", null), new ProposedHunk("Two", "e", "s", null), new ProposedHunk("Three", "e", "s", null)],
    };

    private readonly TutorialViewModel _owner = new(
        new FakePromptResultStore(),
        new FakeApplyOrchestrationService(),
        new FakeApplyHistoryLog(),
        new FakeDialogService(),
        new FakeLlmRunner(),
        new PromptTemplateProvider(),
        new FakeFileSavePickerService(),
        new FakeLocalSettingsService(),
        new FakeBuildTestRunner(),
        new FakeFileChangeApplyService());

    [Fact]
    public void Empty_HasNoSteps()
    {
        Assert.False(_sut.HasSteps);
        Assert.False(_sut.GoNext());
        Assert.False(_sut.GoTo(new ProposedHunk("x", "e", "s", null)));
    }

    [Fact]
    public void Load_StartsAtTheFirstStep()
    {
        _sut.Load(_owner.CreateSteps(_file));

        Assert.True(_sut.HasSteps);
        Assert.Equal(0, _sut.CurrentIndex);
        Assert.False(_sut.CanGoPrevious);
        Assert.True(_sut.CanGoNext);
        Assert.Equal("Step 1 of 3", _sut.Label);
    }

    [Fact]
    public void NextAndPrevious_StopAtTheEnds()
    {
        _sut.Load(_owner.CreateSteps(_file));

        Assert.True(_sut.GoNext());
        Assert.True(_sut.GoNext());
        Assert.False(_sut.GoNext());
        Assert.False(_sut.CanGoNext);
        Assert.Equal(3, _sut.Position);

        Assert.True(_sut.GoPrevious());
        Assert.Equal("Step 2 of 3", _sut.Label);
    }

    [Fact]
    public void GoToHunk_FindsItsStep_AndReloadResets()
    {
        _sut.Load(_owner.CreateSteps(_file));

        Assert.True(_sut.GoTo(_file.Hunks[2]));
        Assert.Equal(2, _sut.CurrentIndex);

        _sut.Load(_owner.CreateSteps(_file));
        Assert.Equal(0, _sut.CurrentIndex);
    }
}

using Paarde.Core.Review;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Review;

public sealed class CodeReviewSettingsViewModelTests : IDisposable
{
    private readonly FakeReviewPolicyProvider _provider = new();
    private readonly FakeDialogService _dialog = new() { ConfirmResultToReturn = true };
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeReviewSettings_").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CodeReviewSettingsViewModel CreateSut() => new(_provider, _dialog, _workingDirectory);

    private static ReviewModeOptionViewModel Option(CodeReviewSettingsViewModel sut, ReviewMode mode) => sut.Modes.Single(m => m.Mode == mode);

    [Fact]
    public void ShowsTheLocalSettings()
    {
        _provider.Set(new ReviewPolicy(ReviewMode.Required, 7, 70, true));

        var sut = CreateSut();

        Assert.Equal(ReviewMode.Required, sut.Mode);
        Assert.True(Option(sut, ReviewMode.Required).IsChecked);
        Assert.Equal(7, sut.LargeFileThreshold);
        Assert.Equal(70, sut.LargeLineThreshold);
        Assert.True(sut.CommitTrailer);
    }

    [Fact]
    public void RaisingTheMode_SavesWithoutAsking()
    {
        var sut = CreateSut();

        Option(sut, ReviewMode.SuperStrict).IsChecked = true;

        Assert.Equal(ReviewMode.SuperStrict, _provider.Local.Mode);
        Assert.Equal(0, _dialog.ConfirmCallCount);
    }

    [Fact]
    public void LoweringTheMode_Asks_AndCancelPutsItBack()
    {
        _provider.Set(ReviewMode.SuperStrict);
        _dialog.ConfirmResultToReturn = false;
        var sut = CreateSut();

        Option(sut, ReviewMode.Off).IsChecked = true;

        Assert.Equal(1, _dialog.ConfirmCallCount);
        Assert.Equal(ReviewMode.SuperStrict, _provider.Local.Mode);
        Assert.True(Option(sut, ReviewMode.SuperStrict).IsChecked);
        Assert.False(Option(sut, ReviewMode.Off).IsChecked);
    }

    [Fact]
    public void LoweringTheMode_Confirmed_Saves()
    {
        _provider.Set(ReviewMode.Required);
        var sut = CreateSut();

        Option(sut, ReviewMode.Off).IsChecked = true;

        Assert.Equal(ReviewMode.Off, _provider.Local.Mode);
    }

    [Fact]
    public void Thresholds_AreClampedToOne()
    {
        var sut = CreateSut();

        sut.LargeFileThreshold = 0;
        sut.LargeLineThreshold = -4;

        Assert.Equal(1, sut.LargeFileThreshold);
        Assert.Equal(1, _provider.Local.LargeLineThreshold);
    }

    [Fact]
    public void ProjectPolicy_LocksLowerModes_WithAReason()
    {
        _provider.Set(ReviewPolicy.Default, new RepoReviewPolicy(MinimumMode: ReviewMode.Required, CommitTrailer: true));

        var sut = CreateSut();

        Assert.False(Option(sut, ReviewMode.Off).IsEnabled);
        Assert.Contains("Required", Option(sut, ReviewMode.Off).LockReason);
        Assert.True(Option(sut, ReviewMode.Required).IsEnabled);
        Assert.True(Option(sut, ReviewMode.Required).IsChecked);
        Assert.True(sut.HasProjectPolicyNote);
        Assert.Contains("commit", sut.ProjectPolicyNote);
    }

    [Fact]
    public void ProjectPolicyProblem_IsShown()
    {
        _provider.Set(ReviewPolicy.Default, ReviewPolicyFile.Parse("nope"));

        var sut = CreateSut();

        Assert.True(sut.HasProjectPolicyProblem);
    }

    [Fact]
    public async Task CreateProjectPolicy_WritesTheFile_AfterConfirming()
    {
        _provider.Set(new ReviewPolicy(ReviewMode.SuperStrict, 4, 40));
        _workingDirectory.SetCurrent(_root);
        var sut = CreateSut();

        await sut.CreateProjectPolicyCommand.ExecuteAsync(null);

        Assert.Equal(ReviewMode.SuperStrict, ReviewPolicyFile.Read(_root)?.MinimumMode);
        Assert.Equal(1, _provider.RefreshCallCount);
        Assert.Contains("Wrote", sut.StatusMessage);
    }

    [Fact]
    public async Task CreateProjectPolicy_Cancelled_WritesNothing()
    {
        _dialog.ConfirmResultToReturn = false;
        _workingDirectory.SetCurrent(_root);
        var sut = CreateSut();

        await sut.CreateProjectPolicyCommand.ExecuteAsync(null);

        Assert.Null(ReviewPolicyFile.Read(_root));
    }
}

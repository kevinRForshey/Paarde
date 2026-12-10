using Paarde.Core.Review;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Review;

public sealed class ReviewPolicyProviderTests : IDisposable
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly string _root = Directory.CreateTempSubdirectory("PaardePolicy_").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private ReviewPolicyProvider CreateSut() => new(_settings, _workingDirectory, _dispatcher);

    [Fact]
    public void Defaults_ToOff()
    {
        using var sut = CreateSut();

        Assert.Equal(ReviewPolicy.Default, sut.Local);
        Assert.Null(sut.Repo);
        Assert.False(sut.Effective.IsEnforced);
    }

    [Fact]
    public async Task ReadsTheLocalSettings()
    {
        await _settings.SaveSettingAsync(CodeReviewSettingsKeys.Mode, "superStrict");
        await _settings.SaveSettingAsync<int?>(CodeReviewSettingsKeys.LargeFileThreshold, 0);
        await _settings.SaveSettingAsync<int?>(CodeReviewSettingsKeys.LargeLineThreshold, 50);
        await _settings.SaveSettingAsync<bool?>(CodeReviewSettingsKeys.CommitTrailer, true);

        using var sut = CreateSut();
        await sut.RefreshAsync();

        Assert.Equal(new ReviewPolicy(ReviewMode.SuperStrict, 1, 50, true), sut.Local);
    }

    [Fact]
    public async Task SaveLocal_SavesAndRaisesPolicyChanged()
    {
        using var sut = CreateSut();
        var raised = 0;
        sut.PolicyChanged += (_, _) => raised++;

        await sut.SaveLocalAsync(new ReviewPolicy(ReviewMode.Required, 5, 6));

        Assert.Equal(ReviewMode.Required, sut.Effective.Mode);
        Assert.Equal(1, raised);
        Assert.Equal("required", await _settings.ReadSettingAsync<string>(CodeReviewSettingsKeys.Mode));
        Assert.Equal(5, await _settings.ReadSettingAsync<int?>(CodeReviewSettingsKeys.LargeFileThreshold));
    }

    [Fact]
    public async Task ProjectPolicy_IsAFloor_ReadWhenTheProjectChanges()
    {
        ReviewPolicyFile.Write(_root, new ReviewPolicy(ReviewMode.SuperStrict, 3, 100));
        using var sut = CreateSut();
        await sut.RefreshAsync();

        _workingDirectory.SetCurrent(_root);
        _dispatcher.RunPending();

        Assert.Equal(ReviewMode.SuperStrict, sut.Repo?.MinimumMode);
        Assert.Equal(ReviewMode.SuperStrict, sut.Effective.Mode);
        Assert.Equal(3, sut.Effective.LargeFileThreshold);
        Assert.Equal("Review enforced by project · Super strict", Paarde.Presentation.Contracts.Services.ReviewPolicyProviderExtensions.BadgeText(sut));
    }

    [Fact]
    public async Task MalformedProjectPolicy_FailsClosed()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".paarde"));
        File.WriteAllText(ReviewPolicyFile.PathIn(_root), "{ nope");
        _workingDirectory.SetCurrent(_root);
        using var sut = CreateSut();

        await sut.RefreshAsync();

        Assert.Equal(ReviewMode.Required, sut.Effective.Mode);
        Assert.NotNull(Paarde.Presentation.Contracts.Services.ReviewPolicyProviderExtensions.PolicyProblem(sut));
    }

    [Fact]
    public async Task FileWatch_Debounces_ThenReReads()
    {
        _workingDirectory.SetCurrent(_root);
        using var sut = CreateSut();
        await sut.RefreshAsync();
        Assert.Null(sut.Repo);

        ReviewPolicyFile.Write(_root, new ReviewPolicy(ReviewMode.Required, 20, 1000));
        _dispatcher.CreatedTimers[0].Tick();

        Assert.Equal(ReviewMode.Required, sut.Repo?.MinimumMode);
    }
}

using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Tutorial;

namespace Paarde.Presentation.Tests.ViewModels.Tutorial;

public sealed class PostApplyChecksTests
{
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeBuildTestRunner _runner = new();
    private readonly PostApplyChecks _sut;

    public PostApplyChecksTests() => _sut = new PostApplyChecks(_settings, _runner);

    [Fact]
    public async Task NoCommands_RunsNothing()
    {
        var outcome = await _sut.RunAsync("/work");

        Assert.Empty(outcome.Messages);
        Assert.Null(outcome.Failure);
        Assert.Equal(0, _runner.RunAsyncCallCount);
    }

    [Fact]
    public async Task BuildAndTestPass_ReportsBoth_AndNoFailure()
    {
        await SetCommandsAsync("dotnet build", "dotnet test");

        var outcome = await _sut.RunAsync("/work");

        Assert.Equal(2, outcome.Messages.Count);
        Assert.Null(outcome.Failure);
        Assert.Equal(["dotnet build", "dotnet test"], _runner.CommandsRun);
    }

    [Fact]
    public async Task BuildFails_SkipsTheTests_AndKeepsTheErrorOutput()
    {
        await SetCommandsAsync("dotnet build", "dotnet test");
        _runner.ResultsToReturn.Enqueue(new CommandResult(1, "stdout", "CS1002: ; expected", TimeSpan.Zero));

        var outcome = await _sut.RunAsync("/work");

        Assert.Equal(["dotnet build"], _runner.CommandsRun);
        Assert.Equal(2, outcome.Messages.Count);
        Assert.Equal(("dotnet build", "CS1002: ; expected"), outcome.Failure);
    }

    [Fact]
    public async Task BuildFails_WithNoTestCommand_HasNoSkipNotice()
    {
        await SetCommandsAsync("dotnet build", null);
        _runner.ResultsToReturn.Enqueue(new CommandResult(1, "only stdout", " ", TimeSpan.Zero));

        var outcome = await _sut.RunAsync("/work");

        _ = Assert.Single(outcome.Messages);
        Assert.Equal(("dotnet build", "only stdout"), outcome.Failure);
    }

    [Fact]
    public async Task TestTimesOut_IsAFailure()
    {
        await SetCommandsAsync(" ", "dotnet test");
        _runner.ThrowOperationCanceledOnNextRun = true;

        var outcome = await _sut.RunAsync("/work");

        Assert.Equal(["dotnet test"], _runner.CommandsRun);
        Assert.Equal("dotnet test", outcome.Failure?.Command);
        Assert.Equal(outcome.Messages.Single(), outcome.Failure?.Output);
    }

    private async Task SetCommandsAsync(string? build, string? test)
    {
        if (build is not null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, build);
        }

        if (test is not null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.TestCommand, test);
        }
    }
}

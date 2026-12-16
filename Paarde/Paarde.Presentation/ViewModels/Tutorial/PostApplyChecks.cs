using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels.Tutorial;

// The build/test commands from Settings, run right after an apply (split out of
// TutorialViewModel). A blank command (saved-but-blank, not merely unset - see SettingsViewModel)
// skips that step; the test command also only runs if the build was skipped or succeeded, since a
// test run against code that doesn't build isn't a meaningful signal.
internal sealed class PostApplyChecks
{
    // A hung build/test command must not hang the whole apply flow. Fixed rather than a second
    // Settings value: unlike a long agentic CLI turn, a build or test still running after this long
    // is realistically stuck, not just slow.
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(300);

    // The status strings for each step, spelled out so a search for a key finds its use.
    private static readonly StepStrings Build = new("Tutorial_ApplySelectedBuildTimedOut", "Tutorial_ApplySelectedBuildSucceeded", "Tutorial_ApplySelectedBuildFailed");
    private static readonly StepStrings Test = new("Tutorial_ApplySelectedTestTimedOut", "Tutorial_ApplySelectedTestSucceeded", "Tutorial_ApplySelectedTestFailed");

    private readonly ILocalSettingsService _localSettingsService;
    private readonly IBuildTestRunner _buildTestRunner;
    private readonly TimeSpan _timeout;

    public PostApplyChecks(ILocalSettingsService localSettingsService, IBuildTestRunner buildTestRunner, TimeSpan? timeout = null)
    {
        _localSettingsService = localSettingsService;
        _buildTestRunner = buildTestRunner;
        _timeout = timeout ?? DefaultTimeout;
    }

    // Messages: one status line per step that ran, for the apply summary. Failure: the command
    // that failed (or timed out) and its output, for "Send errors to Claude"; at most one, since a
    // failed build skips the tests.
    public sealed record Outcome(IReadOnlyList<string> Messages, (string Command, string Output)? Failure);

    public async Task<Outcome> RunAsync(string workingDirectory)
    {
        var messages = new List<string>();

        var buildCommand = await _localSettingsService.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand);
        if (!string.IsNullOrWhiteSpace(buildCommand))
        {
            var failure = await RunStepAsync(buildCommand, workingDirectory, messages, Build);
            if (failure is not null)
            {
                await AddSkippedTestNoticeAsync(messages);
                return new Outcome(messages, failure);
            }
        }

        var testCommand = await _localSettingsService.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand);
        if (string.IsNullOrWhiteSpace(testCommand))
        {
            return new Outcome(messages, null);
        }

        return new Outcome(messages, await RunStepAsync(testCommand, workingDirectory, messages, Test));
    }

    private async Task AddSkippedTestNoticeAsync(List<string> messages)
    {
        var testCommand = await _localSettingsService.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand);
        if (!string.IsNullOrWhiteSpace(testCommand))
        {
            messages.Add("Tutorial_ApplySelectedTestSkippedBuildFailed".Resolve());
        }
    }

    // Returns the failure, or null when the command succeeded.
    private async Task<(string Command, string Output)?> RunStepAsync(string command, string workingDirectory, List<string> messages, StepStrings step)
    {
        var result = await RunWithTimeoutAsync(command, workingDirectory);
        if (result is null)
        {
            var timedOut = string.Format(step.TimedOut.Resolve(), _timeout.TotalSeconds);
            messages.Add(timedOut);
            return (command, timedOut);
        }

        if (result.Succeeded)
        {
            messages.Add(string.Format(step.Succeeded.Resolve(), result.Duration.TotalSeconds));
            return null;
        }

        var output = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
        messages.Add(string.Format(step.Failed.Resolve(), result.ExitCode, output));
        return (command, output);
    }

    // Null means "timed out": IBuildTestRunner.RunAsync only throws OperationCanceledException for
    // a cancellation/timeout, never for an ordinary command failure.
    private async Task<CommandResult?> RunWithTimeoutAsync(string command, string workingDirectory)
    {
        using var timeout = new CancellationTokenSource(_timeout);
        try
        {
            return await _buildTestRunner.RunAsync(command, workingDirectory, timeout.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private sealed record StepStrings(string TimedOut, string Succeeded, string Failed);
}

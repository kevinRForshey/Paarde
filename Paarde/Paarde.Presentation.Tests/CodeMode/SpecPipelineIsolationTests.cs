using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T16 (R5.9, AC-8): a Code-mode run, even one that claims spec tasks, leaves the
// Build review, the Test step's "tasks the agent finished", the trace and Verify as they were. The
// spec pipeline reads the DI IPromptResultStore and ITraceStore, so those are what's checked.
public sealed class SpecPipelineIsolationTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private const string SpecOutput = """{"responseType": "development", "tutorial": "Spec work.", "files": [{ "path": "Spec.cs", "content": "class Spec {}", "steps": [] }], "completedTasks": ["T1"]}""";
    private const string CodeOutput = """{"responseType": "development", "tutorial": "Code work.", "files": [{ "path": "Code.cs", "content": "class Code {}", "steps": [] }], "completedTasks": ["T2"]}""";

    [Fact]
    public async Task CodeRun_AfterABuildRun_LeavesTheSpecPipelineAsItWas()
    {
        var sessions = _host.Get<AgentSessions>();
        var specResults = _host.Get<IPromptResultStore>();
        var runner = _host.Runner;

        runner.ResultToReturn = new LlmRunResult { Success = true, Output = SpecOutput };
        sessions.Spec.Prompt.PromptText = "Build T1";
        await sessions.Spec.Prompt.RunPromptCommand.ExecuteAsync(null);

        _host.Get<IWorkModeService>().Set(WorkMode.Code);
        runner.ResultToReturn = new LlmRunResult { Success = true, Output = CodeOutput };
        sessions.Code.Prompt.PromptText = "Quick fix";
        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);

        // Build review: still the Spec run's file.
        Assert.Equal("Spec.cs", Assert.Single(sessions.Spec.Review.Files).FilePath);
        Assert.Equal("Spec work.", specResults.Tutorial);

        // Test step and Verify: the claimed tasks are the Spec run's only.
        Assert.Equal(["T1"], specResults.CompletedTasks);

        // The Code session has its own.
        Assert.Equal(["T2"], sessions.Code.Results.CompletedTasks);
        Assert.Equal("Code.cs", Assert.Single(sessions.Code.Review.Files).FilePath);
    }

    [Fact]
    public async Task SpecRun_DoesNotShowInCodeModesReview()
    {
        var sessions = _host.Get<AgentSessions>();
        _host.Runner.ResultToReturn = new LlmRunResult { Success = true, Output = SpecOutput };

        sessions.Spec.Prompt.PromptText = "Build T1";
        await sessions.Spec.Prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.Empty(sessions.Code.Review.Files);
        Assert.Empty(sessions.Code.Results.CompletedTasks);
    }

    [Fact]
    public async Task CodeRun_NeverStartsTracing()
    {
        var sessions = _host.Get<AgentSessions>();
        _host.Runner.ResultToReturn = new LlmRunResult { Success = true, Output = CodeOutput };

        sessions.Code.Prompt.PromptText = "Quick fix";
        await sessions.Code.Prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.False(_host.Get<ITraceStore>().IsTracing);
        Assert.Empty(_host.Get<IPromptResultStore>().CompletedTasks);
    }
}

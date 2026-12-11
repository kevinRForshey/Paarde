using System.Runtime.InteropServices;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Readiness;

namespace Paarde.Core.Tests.Readiness;

// specs/ease-of-use T10, T11: each probe over a fake process runner and a temp PATH / HOME.
public sealed class ReadinessProbeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeReady_").FullName;
    private readonly FakeRunner _runner = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private ReadinessContext Context(LlmRunnerKind runner = LlmRunnerKind.ClaudeCli, bool hasKey = false, string? configured = null, string? detected = null) =>
        new(_root, runner, "claude", hasKey, configured, detected);

    // A PATH holding the named executables, so ExecutablePathResolver finds them.
    private string PathWith(params string[] names)
    {
        var bin = Path.Combine(_root, "bin");
        Directory.CreateDirectory(bin);
        foreach (var name in names)
        {
            File.WriteAllText(Path.Combine(bin, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? name + ".exe" : name), string.Empty);
        }

        return bin;
    }

    private string EmptyPath() => Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName;

    [Fact]
    public async Task Agent_FoundAndAnswers_IsOkWithTheVersion()
    {
        _runner.Next = new CommandResult(0, "2.1.332 (Claude Code)\n", string.Empty, TimeSpan.Zero);

        var result = await new AgentProbe(_runner, PathWith("claude")).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Ok, result.State);
        Assert.Equal("Claude Code 2.1.332 found", result.Status);
        Assert.EndsWith("--version", Assert.Single(_runner.Commands));
    }

    [Fact]
    public async Task Agent_NotOnPath_FailsWithoutStartingAProcess()
    {
        var result = await new AgentProbe(_runner, EmptyPath()).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Failed, result.State);
        Assert.Equal("Claude Code wasn't found", result.Status);
        Assert.Empty(_runner.Commands);
    }

    [Fact]
    public async Task Agent_NonZeroExit_Fails()
    {
        _runner.Next = new CommandResult(1, string.Empty, "boom\nmore", TimeSpan.Zero);

        var result = await new AgentProbe(_runner, PathWith("claude")).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Failed, result.State);
        Assert.Equal("boom", result.Detail);
    }

    [Theory]
    [InlineData(true, ReadinessState.Ok)]
    [InlineData(false, ReadinessState.Failed)]
    public async Task Agent_ApiRunner_ChecksTheStoredKeyOnly(bool hasKey, ReadinessState expected)
    {
        var result = await new AgentProbe(_runner, EmptyPath()).CheckAsync(Context(LlmRunnerKind.AnthropicApi, hasKey), default);

        Assert.Equal(expected, result.State);
        Assert.Empty(_runner.Commands);
    }

    [Fact]
    public async Task Agent_Timeout_Propagates()
    {
        _runner.Hang = true;
        using var cts = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AgentProbe(_runner, PathWith("claude")).CheckAsync(Context(), cts.Token));
    }

    [Fact]
    public async Task SignedIn_AuthStatusLoggedIn_IsOk_WithoutTheEmail()
    {
        _runner.Next = new CommandResult(0, "{\n \"loggedIn\": true,\n \"authMethod\": \"claude.ai\",\n \"email\": \"someone@example.com\"\n}", string.Empty, TimeSpan.Zero);

        var result = await new SignedInProbe(_runner, _ => null, _root, PathWith("claude")).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Ok, result.State);
        Assert.Equal("Signed in (claude.ai)", result.Status);
        Assert.DoesNotContain("example.com", result.Status + result.Detail);
        Assert.EndsWith("auth status", Assert.Single(_runner.Commands));
    }

    [Fact]
    public async Task SignedIn_AuthStatusLoggedOut_Fails()
    {
        _runner.Next = new CommandResult(1, "{\"loggedIn\": false}", string.Empty, TimeSpan.Zero);

        var result = await new SignedInProbe(_runner, _ => null, _root, PathWith("claude")).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Failed, result.State);
        Assert.Contains(SignedInProbe.LoginCommand, result.Detail);
    }

    [Fact]
    public async Task SignedIn_OlderCli_FallsBackToTheEnvironment()
    {
        _runner.Next = new CommandResult(1, string.Empty, "error: unknown command 'auth'", TimeSpan.Zero);

        var result = await new SignedInProbe(_runner, n => n == "ANTHROPIC_API_KEY" ? "sk-test" : null, _root, PathWith("claude")).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Ok, result.State);
        Assert.Equal("Using an API key", result.Status);
    }

    [Fact]
    public async Task SignedIn_OlderCli_FallsBackToTheCredentialsFile()
    {
        _runner.Next = new CommandResult(1, string.Empty, "error: unknown command 'auth'", TimeSpan.Zero);
        Directory.CreateDirectory(Path.Combine(_root, ".claude"));
        var probe = new SignedInProbe(_runner, _ => null, _root, PathWith("claude"));

        Assert.Equal(ReadinessState.Warning, (await probe.CheckAsync(Context(), default)).State);

        File.WriteAllText(Path.Combine(_root, ".claude", ".credentials.json"), "{}");
        Assert.Equal(ReadinessState.Ok, (await probe.CheckAsync(Context(), default)).State);
    }

    [Fact]
    public async Task SignedIn_ApiRunner_DoesNotApply()
    {
        var result = await new SignedInProbe(_runner, _ => null, _root, PathWith("claude")).CheckAsync(Context(LlmRunnerKind.AnthropicApi), default);

        Assert.Equal(ReadinessState.NotApplicable, result.State);
        Assert.Empty(_runner.Commands);
    }

    [Theory]
    [InlineData(0, "true", ReadinessState.Ok)]
    [InlineData(128, "", ReadinessState.Warning)]
    public async Task Git_RepositoryOrNot(int exit, string output, ReadinessState expected)
    {
        _runner.Next = new CommandResult(exit, output, exit == 0 ? string.Empty : "fatal: not a git repository", TimeSpan.Zero);

        var result = await new GitProbe(_runner, PathWith("git")).CheckAsync(Context(), default);

        Assert.Equal(expected, result.State);
        Assert.Single(_runner.Commands);
    }

    [Fact]
    public async Task Git_NotOnPath_Fails()
    {
        var result = await new GitProbe(_runner, EmptyPath()).CheckAsync(Context(), default);

        Assert.Equal(ReadinessState.Failed, result.State);
        Assert.Empty(_runner.Commands);
    }

    [Theory]
    [InlineData("dotnet build", null, ReadinessState.Ok, "Will run dotnet build")]
    [InlineData(null, "npm test", ReadinessState.Ok, "Will run npm test (detected)")]
    [InlineData(null, null, ReadinessState.Warning, "No build or test commands")]
    public async Task Checks_ConfiguredDetectedOrNone(string? configured, string? detected, ReadinessState state, string status)
    {
        var result = await new ChecksProbe().CheckAsync(Context(configured: configured, detected: detected), default);

        Assert.Equal(state, result.State);
        Assert.Equal(status, result.Status);
    }

    private sealed class FakeRunner : IBuildTestRunner
    {
        public List<string> Commands { get; } = new();

        public CommandResult Next { get; set; } = new(0, string.Empty, string.Empty, TimeSpan.Zero);

        public bool Hang { get; set; }

        public async Task<CommandResult> RunAsync(string command, string workingDirectoryPath, CancellationToken cancellationToken = default)
        {
            Commands.Add(command);
            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Next;
        }
    }
}

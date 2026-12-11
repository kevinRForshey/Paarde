using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Core.Readiness;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Readiness;

namespace Paarde.Presentation.Tests.ViewModels.Readiness;

// specs/ease-of-use T12, T13: the Project step's Ready to go card and the agent gate.
public class ReadinessViewModelTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeReady_").FullName;
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeSecureStorageService _secrets = new();
    private readonly FakeFilePickerService _picker = new();
    private readonly FakeGitService _git = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FlowCoordinator _coordinator;
    private readonly Dictionary<ReadinessCheckKind, FakeProbe> _probes = new()
    {
        [ReadinessCheckKind.Agent] = new(ReadinessCheckKind.Agent, new(ReadinessState.Ok, "Claude Code 2.1 found")),
        [ReadinessCheckKind.SignedIn] = new(ReadinessCheckKind.SignedIn, new(ReadinessState.Ok, "Signed in")),
        [ReadinessCheckKind.Git] = new(ReadinessCheckKind.Git, new(ReadinessState.Ok, "Git repository")),
        [ReadinessCheckKind.Checks] = new(ReadinessCheckKind.Checks, new(ReadinessState.Ok, "Will run dotnet test")),
    };

    public ReadinessViewModelTests()
    {
        _coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private async Task<ReadinessViewModel> OpenAsync()
    {
        var sut = new ReadinessViewModel(_coordinator, _probes.Values, _settings, _secrets, _picker, _git, _navigation)
        {
            Limit = TimeSpan.FromMilliseconds(200),
        };
        _workingDirectory.SetCurrent(_root);
        await sut.Completion;
        return sut;
    }

    [Fact]
    public async Task OpeningAProject_RunsEveryCheck_AndCollapsesWhenAllIsWell()
    {
        var sut = await OpenAsync();

        Assert.All(_probes.Values, p => Assert.Equal(1, p.Calls));
        Assert.True(sut.IsAllGood);
        Assert.False(sut.ShowRows);
        Assert.Equal("Ready to go ✓", sut.SummaryText);
        Assert.False(sut.IsBlocked);
        Assert.Null(sut.Reason);
        Assert.Equal("✓", sut.Row(ReadinessCheckKind.Agent).Glyph);

        sut.ToggleExpandedCommand.Execute(null);
        Assert.True(sut.ShowRows);
    }

    [Fact]
    public async Task AgentMissing_BlocksTheAgent_AndOffersAFix()
    {
        _probes[ReadinessCheckKind.Agent].Result = new(ReadinessState.Failed, "Claude Code wasn't found");
        var changed = 0;
        var sut = new ReadinessViewModel(_coordinator, _probes.Values, _settings, _secrets, _picker, _git, _navigation);
        sut.Changed += (_, _) => changed++;
        _workingDirectory.SetCurrent(_root);
        await sut.Completion;

        Assert.True(sut.IsBlocked);
        Assert.Equal(ReadinessViewModel.AgentBlockedReason, sut.Reason);
        Assert.False(sut.IsAllGood);
        Assert.True(sut.ShowRows);
        Assert.True(changed > 0);
        var row = sut.Row(ReadinessCheckKind.Agent);
        Assert.Equal("✕", row.Glyph);
        Assert.Equal("Choose executable…", row.ActionLabel);
        Assert.Same(sut.ChooseExecutableCommand, row.ActionCommand);
        Assert.Equal(ReadinessViewModel.InstallUrl, row.LinkUrl);
    }

    [Fact]
    public async Task NoApiKey_OffersSettings()
    {
        _probes[ReadinessCheckKind.Agent].Result = new(ReadinessState.Failed, "No Anthropic API key stored");
        var sut = await OpenAsync();

        var row = sut.Row(ReadinessCheckKind.Agent);
        Assert.Equal("Open Settings", row.ActionLabel);
        row.ActionCommand!.Execute(null);
        Assert.Equal(typeof(SettingsViewModel).FullName, _navigation.LastPageKey);
    }

    // R1.6: a folder that isn't a repository yet is fine to start in.
    [Fact]
    public async Task NotARepository_IsStillReady_AndInitializesOnRequest()
    {
        _probes[ReadinessCheckKind.Git].Result = new(ReadinessState.Warning, "Not a git repository yet");
        var sut = await OpenAsync();

        Assert.True(sut.IsAllGood);
        var row = sut.Row(ReadinessCheckKind.Git);
        Assert.Equal("Initialize a repository", row.ActionLabel);

        _probes[ReadinessCheckKind.Git].Result = new(ReadinessState.Ok, "Git repository");
        await sut.InitializeGitCommand.ExecuteAsync(null);
        await sut.Completion;

        Assert.Contains("init", _git.Calls);
        Assert.True(row.IsOk);
        Assert.Null(row.ActionLabel);
    }

    [Fact]
    public async Task ChecksMissing_IsNotReady_AndSavesCommandsInline()
    {
        _probes[ReadinessCheckKind.Checks].Result = new(ReadinessState.Warning, "No build or test commands");
        var sut = await OpenAsync();

        Assert.False(sut.IsAllGood);
        Assert.False(sut.IsBlocked);
        sut.Row(ReadinessCheckKind.Checks).ActionCommand!.Execute(null);
        Assert.True(sut.IsEditingChecks);

        sut.BuildCommand = " make ";
        sut.TestCommand = "make test";
        await sut.SaveChecksCommand.ExecuteAsync(null);
        await sut.Completion;

        Assert.False(sut.IsEditingChecks);
        Assert.Equal("make", await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand));
        Assert.Equal("make test", await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand));
        Assert.Equal("make · make test", _probes[ReadinessCheckKind.Checks].LastContext!.ConfiguredChecks);
    }

    [Fact]
    public async Task ChoosingAnExecutable_SavesIt_AndChecksAgain()
    {
        _probes[ReadinessCheckKind.Agent].Result = new(ReadinessState.Failed, "Claude Code wasn't found");
        var sut = await OpenAsync();
        _picker.FilesToReturn = ["/opt/claude/bin/claude"];
        _probes[ReadinessCheckKind.Agent].Result = new(ReadinessState.Ok, "Claude Code 2.1 found");

        await sut.ChooseExecutableCommand.ExecuteAsync(null);
        await sut.Completion;

        Assert.Equal("/opt/claude/bin/claude", await _settings.ReadSettingAsync<string>(ClaudeCliSettingsKeys.ExecutablePath));
        Assert.Equal("/opt/claude/bin/claude", _probes[ReadinessCheckKind.Agent].LastContext!.CliExecutable);
        Assert.False(sut.IsBlocked);
    }

    [Fact]
    public async Task Context_ComesFromSettings()
    {
        await _settings.SaveSettingAsync(LlmRunnerSettingsKeys.SelectedRunner, nameof(LlmRunnerKind.AnthropicApi));
        await _secrets.SaveAsync(AnthropicApiSettingsKeys.ApiKey, "sk-test");
        File.WriteAllText(Path.Combine(_root, "package.json"), "{\"scripts\":{\"build\":\"tsc\",\"test\":\"jest\"}}");

        await OpenAsync();

        var context = _probes[ReadinessCheckKind.Agent].LastContext!;
        Assert.Equal(_root, context.ProjectFolder);
        Assert.Equal(LlmRunnerKind.AnthropicApi, context.Runner);
        Assert.True(context.HasApiKey);
        Assert.Equal(ClaudeCliOptions.Default.ExecutablePath, context.CliExecutable);
        Assert.Null(context.ConfiguredChecks);
        Assert.NotNull(context.DetectedChecks);
    }

    // NFR-3: a probe that hangs doesn't hold up the card.
    [Fact]
    public async Task AHangingProbe_BecomesAWarning()
    {
        _probes[ReadinessCheckKind.Git].Hang = true;
        var sut = await OpenAsync();

        var row = sut.Row(ReadinessCheckKind.Git);
        Assert.Equal(ReadinessState.Warning, row.State);
        Assert.Equal("Didn't answer in 5 s", row.Status);
        Assert.True(sut.Row(ReadinessCheckKind.Agent).IsOk);
    }

    [Fact]
    public async Task NotApplicableRows_AreHidden()
    {
        _probes[ReadinessCheckKind.SignedIn].Result = ReadinessResult.NotApplicable;
        var sut = await OpenAsync();

        Assert.False(sut.Row(ReadinessCheckKind.SignedIn).IsVisible);
        Assert.True(sut.IsAllGood);
    }

    // R1.5: a run failed to sign in. The row stays ✕ until Check again.
    [Fact]
    public async Task SignInFailure_ShowsOnTheRow_UntilCheckAgain()
    {
        var sut = await OpenAsync();

        sut.MarkSignedInFailed();

        var row = sut.Row(ReadinessCheckKind.SignedIn);
        Assert.True(row.IsFailed);
        Assert.Equal(SignedInProbe.LoginCommand, row.CopyText);
        Assert.False(sut.IsAllGood);
        Assert.False(sut.IsBlocked);

        _coordinator.GoTo(Paarde.Core.Flow.FlowStep.Spec);
        _coordinator.GoTo(Paarde.Core.Flow.FlowStep.Folder);
        await sut.Completion;
        Assert.True(row.IsFailed);

        await sut.CheckAgainCommand.ExecuteAsync(null);

        Assert.True(row.IsOk);
        Assert.True(sut.IsAllGood);
    }

    // T15: a run's sign-in failure reaches the card, and Check again clears it on the prompt too.
    [Fact]
    public async Task ARunsSignInFailure_MarksTheRow()
    {
        var llm = new FakeLlmRunner { ResultToReturn = new() { Success = false, ExitCode = 1, ErrorMessage = "Not logged in · Please run /login" } };
        var prompt = new PromptViewModel(llm, _settings, new FakeFolderPickerService(), _picker, new FakePromptResultStore(), new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), _workingDirectory, new FakeUiDispatcher());
        var sut = new ReadinessViewModel(_coordinator, _probes.Values, _settings, _secrets, _picker, _git, _navigation, prompt: prompt);
        _workingDirectory.SetCurrent(_root);
        await sut.Completion;
        prompt.PromptText = "Add a flag";

        await prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.True(sut.Row(ReadinessCheckKind.SignedIn).IsFailed);

        await sut.CheckAgainCommand.ExecuteAsync(null);

        Assert.False(prompt.IsSignInProblem);
        Assert.True(sut.Row(ReadinessCheckKind.SignedIn).IsOk);
    }

    [Fact]
    public async Task ShowingTheProjectStep_ChecksAgain()
    {
        await OpenAsync();
        _coordinator.GoTo(Paarde.Core.Flow.FlowStep.Spec);

        _coordinator.GoTo(Paarde.Core.Flow.FlowStep.Folder);

        Assert.All(_probes.Values, p => Assert.Equal(2, p.Calls));
    }

    private sealed class FakeProbe(ReadinessCheckKind kind, ReadinessResult result) : IReadinessProbe
    {
        public ReadinessCheckKind Kind { get; } = kind;

        public ReadinessResult Result { get; set; } = result;

        public bool Hang { get; set; }

        public int Calls { get; private set; }

        public ReadinessContext? LastContext { get; private set; }

        public async Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken)
        {
            Calls++;
            LastContext = context;
            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Result;
        }
    }
}

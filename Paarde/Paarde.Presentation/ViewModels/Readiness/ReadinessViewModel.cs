using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Models;
using Paarde.Core.Readiness;
using Paarde.Core.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Readiness;

// specs/ease-of-use R1: the Project step's Ready to go card. Runs every probe in parallel under one
// 5 s limit when a project opens, when the Project step is shown (which also covers coming back
// from Settings) and on Check again. Also the IAgentGate the agent actions consult (R1.4).
public sealed partial class ReadinessViewModel : ObservableObject, IAgentGate
{
    public const string InstallUrl = "https://docs.claude.com/en/docs/claude-code/setup";

    public const string AgentBlockedReason = "Fix the agent setup on the Project step.";

    // NFR-3: the whole check answers within 5 s. Tests shorten it.
    internal TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(5);

    private readonly IFlowCoordinator _coordinator;
    private readonly IReadOnlyList<IReadinessProbe> _probes;
    private readonly ILocalSettingsService _settings;
    private readonly ISecureStorageService _secrets;
    private readonly IFilePickerService _filePicker;
    private readonly IGitService _git;
    private readonly INavigationService _navigation;
    private readonly ILogger<ReadinessViewModel> _logger;
    private readonly PromptViewModel? _prompt;
    private CancellationTokenSource? _run;
    private bool _signedInFailed;

    public ReadinessViewModel(
        IFlowCoordinator coordinator,
        IEnumerable<IReadinessProbe> probes,
        ILocalSettingsService settings,
        ISecureStorageService secrets,
        IFilePickerService filePicker,
        IGitService git,
        INavigationService navigation,
        ILogger<ReadinessViewModel>? logger = null,
        PromptViewModel? prompt = null,
        IBackgroundActivity? activity = null)
    {
        _prompt = prompt;
        _activity = activity;
        if (prompt is not null)
        {
            prompt.SignInFailed += (_, _) => MarkSignedInFailed();
        }

        _coordinator = coordinator;
        _probes = probes.ToList();
        _settings = settings;
        _secrets = secrets;
        _filePicker = filePicker;
        _git = git;
        _navigation = navigation;
        _logger = logger ?? NullLogger<ReadinessViewModel>.Instance;
        Rows =
        [
            new(ReadinessCheckKind.Agent, "Agent"),
            new(ReadinessCheckKind.SignedIn, "Signed in"),
            new(ReadinessCheckKind.Git, "git"),
            new(ReadinessCheckKind.Checks, "Checks"),
        ];
        coordinator.PropertyChanged += OnCoordinatorChanged;
    }

    public IReadOnlyList<ReadinessRowViewModel> Rows { get; }

    public event EventHandler? Changed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllGood), nameof(SummaryText), nameof(ShowRows))]
    private bool isChecking;

    // The shell's spinner shows while this runs (IBackgroundActivity).
    private readonly IBackgroundActivity? _activity;
    private IDisposable? _activityToken;

    partial void OnIsCheckingChanged(bool value) => _activityToken = _activity.Follow(_activityToken, value, "Checking your setup…");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRows), nameof(ExpandLabel))]
    private bool isExpanded;

    // Set by the view's inline Checks editor.
    [ObservableProperty]
    private string buildCommand = string.Empty;

    [ObservableProperty]
    private string testCommand = string.Empty;

    [ObservableProperty]
    private bool isEditingChecks;

    // R1.6: every row ✓, or ⚠ only on git (a folder that isn't a repository yet is fine to start).
    public bool IsAllGood => !IsChecking && Rows.Where(r => r.IsVisible).All(r => r.IsOk || (r.Kind == ReadinessCheckKind.Git && r.IsWarning));

    public bool ShowRows => !IsAllGood || IsExpanded;

    public string ExpandLabel => IsExpanded ? "Hide" : "Details";

    public string SummaryText => IsChecking ? "Checking your setup…" : IsAllGood ? "Ready to go ✓" : "Ready to go?";

    public bool IsBlocked => Row(ReadinessCheckKind.Agent).IsFailed;

    public string? Reason => IsBlocked ? AgentBlockedReason : null;

    // Tests await the last check.
    internal Task Completion { get; private set; } = Task.CompletedTask;

    public ReadinessRowViewModel Row(ReadinessCheckKind kind) => Rows.First(r => r.Kind == kind);

    [RelayCommand]
    private Task CheckAgainAsync()
    {
        _signedInFailed = false;
        if (_prompt is not null)
        {
            _prompt.IsSignInProblem = false;
        }

        return CheckAsync();
    }

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    // R1.5: a run failed with a sign-in error. The row shows ✕ until Check again.
    public void MarkSignedInFailed()
    {
        _signedInFailed = true;
        var row = Row(ReadinessCheckKind.SignedIn);
        row.Show(new ReadinessResult(ReadinessState.Failed, "The agent isn't signed in", $"Run \"{SignedInProbe.LoginCommand}\" in a terminal, then Check again."));
        SetActions(row);
        Publish();
    }

    public Task CheckAsync()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        if (string.IsNullOrWhiteSpace(folder))
        {
            return Task.CompletedTask;
        }

        _run?.Cancel();
        _run = new CancellationTokenSource();
        Completion = RunAsync(folder, _run.Token);
        return Completion;
    }

    private async Task RunAsync(string folder, CancellationToken cancellation)
    {
        try
        {
            IsChecking = true;
            foreach (var row in Rows)
            {
                row.ClearActions();
                row.Show(new ReadinessResult(ReadinessState.Checking, "Checking…"));
            }

            var context = await ReadContextAsync(folder);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(Limit);
            var results = await Task.WhenAll(_probes.Select(p => ProbeAsync(p, context, limit.Token)));
            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            foreach (var (kind, result) in results)
            {
                var row = Row(kind);
                row.Show(kind == ReadinessCheckKind.SignedIn && _signedInFailed && result.State != ReadinessState.NotApplicable
                    ? new ReadinessResult(ReadinessState.Failed, "The agent isn't signed in", $"Run \"{SignedInProbe.LoginCommand}\" in a terminal, then Check again.")
                    : result);
                SetActions(row);
            }

            IsChecking = false;
            Publish();
        }
        // Boundary: reading settings or a probe failing unexpectedly must not take the page down.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The ready check failed.");
            IsChecking = false;
            Publish();
        }
    }

    private async Task<(ReadinessCheckKind, ReadinessResult)> ProbeAsync(IReadinessProbe probe, ReadinessContext context, CancellationToken token)
    {
        try
        {
            return (probe.Kind, await probe.CheckAsync(context, token));
        }
        catch (OperationCanceledException)
        {
            return (probe.Kind, new ReadinessResult(ReadinessState.Warning, "Didn't answer in 5 s"));
        }
        // Boundary: one probe failing (a process that can't start) is that row's problem only.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ready check {Kind} failed.", probe.Kind);
            return (probe.Kind, new ReadinessResult(ReadinessState.Warning, "Couldn't check", ex.Message));
        }
    }

    private async Task<ReadinessContext> ReadContextAsync(string folder)
    {
        var savedRunner = await _settings.ReadSettingAsync<string>(LlmRunnerSettingsKeys.SelectedRunner);
        var runner = Enum.TryParse<LlmRunnerKind>(savedRunner, out var parsed) ? parsed : LlmRunnerKind.ClaudeCli;
        var executable = await _settings.ReadSettingAsync<string>(ClaudeCliSettingsKeys.ExecutablePath);
        var hasKey = runner == LlmRunnerKind.AnthropicApi && !string.IsNullOrWhiteSpace(await _secrets.ReadAsync(AnthropicApiSettingsKeys.ApiKey));
        var build = await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand) ?? string.Empty;
        var test = await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand) ?? string.Empty;
        var configured = string.Join(" · ", new[] { build, test }.Where(c => !string.IsNullOrWhiteSpace(c)));
        var detected = RunConfigurationDetector.DetectChecks(folder).FirstOrDefault();
        BuildCommand = build.Length > 0 ? build : detected?.BuildCommand ?? string.Empty;
        TestCommand = test.Length > 0 ? test : detected?.TestCommand ?? string.Empty;
        return new ReadinessContext(
            folder,
            runner,
            string.IsNullOrWhiteSpace(executable) ? ClaudeCliOptions.Default.ExecutablePath : executable,
            hasKey,
            configured.Length > 0 ? configured : null,
            detected?.Display);
    }

    // R1.2: one action per row that isn't ✓.
    private void SetActions(ReadinessRowViewModel row)
    {
        row.ClearActions();
        if (row.IsOk || row.IsChecking || !row.IsVisible)
        {
            return;
        }

        switch (row.Kind)
        {
            case ReadinessCheckKind.Agent when row.Status.StartsWith("No Anthropic API key", StringComparison.Ordinal):
                row.ActionLabel = "Open Settings";
                row.ActionCommand = OpenSettingsCommand;
                break;
            case ReadinessCheckKind.Agent:
                row.ActionLabel = "Choose executable…";
                row.ActionCommand = ChooseExecutableCommand;
                row.LinkLabel = "How to install";
                row.LinkUrl = InstallUrl;
                break;
            case ReadinessCheckKind.SignedIn:
                row.ActionLabel = "Copy login command";
                row.CopyText = SignedInProbe.LoginCommand;
                break;
            case ReadinessCheckKind.Git when row.IsWarning:
                row.ActionLabel = "Initialize a repository";
                row.ActionCommand = InitializeGitCommand;
                break;
            case ReadinessCheckKind.Checks:
                row.ActionLabel = "Set commands";
                row.ActionCommand = EditChecksCommand;
                break;
        }
    }

    [RelayCommand]
    private void OpenSettings() => _navigation.NavigateTo(typeof(SettingsViewModel).FullName!);

    [RelayCommand]
    private async Task ChooseExecutableAsync()
    {
        try
        {
            var picked = await _filePicker.PickFilesAsync(new FilePickerRequest("Choose the claude executable", false, []));
            if (picked.Count == 0)
            {
                return;
            }

            await _settings.SaveSettingAsync(ClaudeCliSettingsKeys.ExecutablePath, picked[0]);
            await CheckAsync();
        }
        // Boundary: a picker or settings failure shows on the row instead of crashing the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Choosing the claude executable failed.");
            Row(ReadinessCheckKind.Agent).Detail = $"Couldn't save that: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task InitializeGitAsync()
    {
        var row = Row(ReadinessCheckKind.Git);
        try
        {
            var result = await _git.InitAsync(_coordinator.WorkingDirectoryPath);
            if (result.ExitCode != 0)
            {
                row.Detail = $"git init failed: {result.StandardError.Trim()}";
                return;
            }

            await CheckAsync();
        }
        // Boundary: git failing to start shows on the row.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "git init failed.");
            row.Detail = $"git init failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void EditChecks() => IsEditingChecks = true;

    [RelayCommand]
    private async Task SaveChecksAsync()
    {
        try
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, BuildCommand.Trim());
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.TestCommand, TestCommand.Trim());
            IsEditingChecks = false;
            await CheckAsync();
        }
        // Boundary: a settings write failing shows on the row.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Saving the check commands failed.");
            Row(ReadinessCheckKind.Checks).Detail = $"Couldn't save: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelEditChecks() => IsEditingChecks = false;

    private void Publish()
    {
        OnPropertyChanged(nameof(IsAllGood));
        OnPropertyChanged(nameof(ShowRows));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(Reason));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnCoordinatorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath)
            || (e.PropertyName == nameof(IFlowCoordinator.CurrentStep) && _coordinator.CurrentStep == FlowStep.Folder && !IsChecking))
        {
            _signedInFailed = e.PropertyName != nameof(IFlowCoordinator.WorkingDirectoryPath) && _signedInFailed;
            _ = CheckAsync();
        }
    }
}

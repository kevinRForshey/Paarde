using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// specs/headroom-setup-flow R1: the inline setup panel under Settings > Headroom, opened by "Check
// Headroom status now". Each step shows its current state and, when it's the next thing to do, the
// button that does it: uv (needed to install), the Headroom CLI (`uv tool install`), the local proxy
// (`headroom proxy`), and the open project's wiring (`headroom init claude`). Below them is the
// "Route all prompts through Headroom" checkbox (R3).
//
// Owned by SettingsViewModel rather than navigated to, so it lives exactly as long as the page.
public partial class HeadroomSetupViewModel : ObservableObject
{
    public const string UvInstallUrl = "https://docs.astral.sh/uv/getting-started/installation/";

    private readonly IHeadroomService _headroomService;
    private readonly IHeadroomProxyManager _proxyManager;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IHeadroomStatusStore _statusStore;

    private bool _isLoadingRouteSetting;

    public HeadroomSetupViewModel(IHeadroomService headroomService, IHeadroomProxyManager proxyManager, ILocalSettingsService localSettingsService, IHeadroomStatusStore statusStore, IBackgroundActivity? activity = null)
    {
        _headroomService = headroomService;
        _proxyManager = proxyManager;
        _localSettingsService = localSettingsService;
        _statusStore = statusStore;
        _activity = activity;
    }

    [ObservableProperty]
    private bool isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(InstallCliCommand), nameof(StartProxyCommand), nameof(WireProjectCommand))]
    private bool isBusy;

    // The shell's spinner shows while this runs (IBackgroundActivity).
    private readonly IBackgroundActivity? _activity;
    private IDisposable? _activityToken;

    partial void OnIsBusyChanged(bool value) => _activityToken = _activity.Follow(_activityToken, value, string.IsNullOrEmpty(BusyText) ? "Setting up Headroom…" : BusyText);

    [ObservableProperty]
    private string busyText = string.Empty;

    [ObservableProperty]
    private bool isUvAvailable;

    [ObservableProperty]
    private string uvStatusText = string.Empty;

    [ObservableProperty]
    private bool isCliInstalled;

    [ObservableProperty]
    private string cliStatusText = string.Empty;

    [ObservableProperty]
    private bool isProxyReady;

    [ObservableProperty]
    private string proxyStatusText = string.Empty;

    [ObservableProperty]
    private string? projectPath;

    [ObservableProperty]
    private bool isProjectWired;

    [ObservableProperty]
    private string wiringStatusText = string.Empty;

    [ObservableProperty]
    private bool routeAllPrompts;

    // The last failed step's output (stderr, else stdout), so a failed install says why.
    [ObservableProperty]
    private string lastError = string.Empty;

    [ObservableProperty]
    private string summaryMessage = string.Empty;

    [ObservableProperty]
    private NotificationSeverity summarySeverity = NotificationSeverity.Informational;

    public bool IsIdle => !IsBusy;

    public bool CanInstallCli => IsUvAvailable && !IsCliInstalled;

    public bool CanStartProxy => IsCliInstalled && !IsProxyReady;

    public bool CanWireProject => IsCliInstalled && !string.IsNullOrWhiteSpace(ProjectPath) && !IsProjectWired;

    public int ProxyPort => _proxyManager.Port;

    public async Task OpenAsync()
    {
        IsOpen = true;
        await RefreshAsync();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RefreshAsync()
    {
        await RunBusyAsync("Checking Headroom…", async () =>
        {
            LastError = string.Empty;
            await ReadStateAsync();
        });
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task InstallCliAsync()
    {
        await RunBusyAsync("Installing Headroom with uv (this can take a minute)…", async () =>
        {
            var result = await _headroomService.InstallAsync();
            LastError = result.Succeeded ? string.Empty : DescribeFailure("uv tool install headroom-ai[all]", result.StandardError, result.StandardOutput);
            await ReadStateAsync();
        });
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task StartProxyAsync()
    {
        await RunBusyAsync($"Starting the Headroom proxy on port {ProxyPort}…", async () =>
        {
            LastError = await _proxyManager.EnsureRunningAsync() ?? string.Empty;
            await ReadStateAsync();
        });
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task WireProjectAsync()
    {
        if (string.IsNullOrWhiteSpace(ProjectPath))
        {
            return;
        }

        var projectPath = ProjectPath;
        await RunBusyAsync("Wiring this project (headroom init claude)…", async () =>
        {
            var result = await _headroomService.RunInitClaudeAsync(projectPath);
            LastError = result.Succeeded ? string.Empty : DescribeFailure("headroom init claude", result.StandardError, result.StandardOutput);
            await ReadStateAsync();
        });
    }

    partial void OnRouteAllPromptsChanged(bool value)
    {
        if (_isLoadingRouteSetting)
        {
            return;
        }

        _ = _localSettingsService.SaveSettingAsync(HeadroomSettingsKeys.RouteAllPrompts, value);
        UpdateSummary();
    }

    private async Task RunBusyAsync(string busyText, Func<Task> action)
    {
        BusyText = busyText;
        IsBusy = true;
        try
        {
            await action();
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
        }
    }

    private async Task ReadStateAsync()
    {
        _isLoadingRouteSetting = true;
        try
        {
            RouteAllPrompts = await _localSettingsService.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts) ?? false;
        }
        finally
        {
            _isLoadingRouteSetting = false;
        }

        IsUvAvailable = _headroomService.IsUvAvailable();
        UvStatusText = IsUvAvailable
            ? "uv is installed."
            : $"uv wasn't found. Headroom is installed with uv - install uv ({UvInstallUrl}), then Refresh.";

        IsCliInstalled = _headroomService.IsInstalled();
        if (IsCliInstalled)
        {
            var version = await _headroomService.GetVersionAsync();
            CliStatusText = version is null ? "Headroom is installed." : $"Headroom {version} is installed.";
        }
        else
        {
            CliStatusText = IsUvAvailable
                ? "Headroom isn't installed. Install runs: uv tool install \"headroom-ai[all]\""
                : "Headroom isn't installed (needs uv first).";
        }

        IsProxyReady = IsCliInstalled && await _headroomService.IsProxyReadyAsync(ProxyPort);
        ProxyStatusText = IsProxyReady
            ? $"The proxy is running on 127.0.0.1:{ProxyPort}."
            : IsCliInstalled
                ? $"The proxy isn't running on 127.0.0.1:{ProxyPort}."
                : "The proxy needs Headroom installed first.";

        ProjectPath = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory);
        if (string.IsNullOrWhiteSpace(ProjectPath))
        {
            IsProjectWired = false;
            WiringStatusText = "Open a project to wire it into Headroom.";
        }
        else if (!IsCliInstalled)
        {
            IsProjectWired = false;
            WiringStatusText = "Wiring this project needs Headroom installed first.";
        }
        else
        {
            IsProjectWired = await _headroomService.IsProjectWiredAsync(ProjectPath);
            WiringStatusText = IsProjectWired
                ? "This project is wired (headroom init claude has been run)."
                : "This project isn't wired yet. Wire runs: headroom init claude";
        }

        OnPropertyChanged(nameof(CanInstallCli));
        OnPropertyChanged(nameof(CanStartProxy));
        OnPropertyChanged(nameof(CanWireProject));
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        (SummaryMessage, SummarySeverity) = (IsUvAvailable, IsCliInstalled, IsProxyReady, RouteAllPrompts) switch
        {
            (false, false, _, _) => ("Headroom isn't installed, and uv (used to install it) wasn't found.", NotificationSeverity.Warning),
            (_, false, _, true) => ("Headroom isn't installed, but prompts are set to route through it - they'll fail until it's installed.", NotificationSeverity.Error),
            (_, false, _, _) => ("Headroom isn't installed.", NotificationSeverity.Warning),
            (_, true, false, true) => ("Prompts route through Headroom; the proxy will be started on the next prompt.", NotificationSeverity.Informational),
            (_, true, true, true) => ("Headroom is ready and prompts route through it.", NotificationSeverity.Success),
            _ => ("Headroom is installed. Prompts go directly to Anthropic.", NotificationSeverity.Success),
        };

        _statusStore.SetResult(SummaryMessage, SummarySeverity);
    }

    private static string DescribeFailure(string command, string standardError, string standardOutput)
    {
        var detail = string.IsNullOrWhiteSpace(standardError) ? standardOutput : standardError;
        detail = detail.Trim();
        const int MaxLength = 600;
        if (detail.Length > MaxLength)
        {
            detail = "…" + detail[^MaxLength..];
        }

        return string.IsNullOrEmpty(detail) ? $"{command} failed." : $"{command} failed:\n{detail}";
    }
}

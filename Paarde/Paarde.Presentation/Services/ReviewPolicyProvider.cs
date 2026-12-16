using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/enforced-code-review T8, T8a. Reads the local settings once at start and again on
// RefreshAsync, and the project's policy whenever the working directory changes or the file
// changes on disk (watched with a 300 ms debounce, like spec.json).
public sealed class ReviewPolicyProvider : IReviewPolicyProvider, IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);

    private readonly ILocalSettingsService _settings;
    private readonly IWorkingDirectoryContext _workingDirectory;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _logger;
    private readonly IUiTimer _debounce;
    private FileSystemWatcher? _watcher;
    private string _watchedRoot = string.Empty;

    public ReviewPolicyProvider(ILocalSettingsService settings, IWorkingDirectoryContext workingDirectory, IUiDispatcher dispatcher, ILogger<ReviewPolicyProvider>? logger = null)
    {
        _settings = settings;
        _workingDirectory = workingDirectory;
        _dispatcher = dispatcher;
        _logger = logger ?? NullLogger<ReviewPolicyProvider>.Instance;
        _debounce = dispatcher.CreateTimer(Debounce, () =>
        {
            _debounce!.Stop();
            ReloadRepo();
        });
        _workingDirectory.Changed += _ => _dispatcher.Post(ReloadRepo);
        Effective = Local;
        _ = LoadAsync();
    }

    public ReviewPolicy Local { get; private set; } = ReviewPolicy.Default;

    public RepoReviewPolicy? Repo { get; private set; }

    public ReviewPolicy Effective { get; private set; }

    public event EventHandler? PolicyChanged;

    public async Task RefreshAsync()
    {
        // A save while the read is in flight wins: the read saw the settings from before it.
        var version = _localVersion;
        var local = await ReadLocalAsync();
        if (version == _localVersion)
        {
            Local = local;
        }

        ReloadRepo();
    }

    private int _localVersion;

    public async Task SaveLocalAsync(ReviewPolicy policy)
    {
        _localVersion++;
        Local = policy;
        Update();
        await _settings.SaveSettingAsync(CodeReviewSettingsKeys.Mode, ReviewPolicyFile.ModeName(policy.Mode));
        await _settings.SaveSettingAsync(CodeReviewSettingsKeys.LargeFileThreshold, policy.LargeFileThreshold);
        await _settings.SaveSettingAsync(CodeReviewSettingsKeys.LargeLineThreshold, policy.LargeLineThreshold);
        await _settings.SaveSettingAsync(CodeReviewSettingsKeys.CommitTrailer, policy.CommitTrailer);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce.Stop();
    }

    private async Task LoadAsync()
    {
        try
        {
            await RefreshAsync();
        }
        // Boundary: start-up load with no caller to report to. Corrupt settings keep the defaults.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't read the code review settings; using the defaults.");
        }
    }

    private async Task<ReviewPolicy> ReadLocalAsync()
    {
        var mode = ReviewPolicyFile.ParseMode(await _settings.ReadSettingAsync<string>(CodeReviewSettingsKeys.Mode)) ?? ReviewMode.Off;
        var files = await _settings.ReadSettingAsync<int?>(CodeReviewSettingsKeys.LargeFileThreshold) ?? ReviewPolicy.DefaultLargeFileThreshold;
        var lines = await _settings.ReadSettingAsync<int?>(CodeReviewSettingsKeys.LargeLineThreshold) ?? ReviewPolicy.DefaultLargeLineThreshold;
        var trailer = await _settings.ReadSettingAsync<bool?>(CodeReviewSettingsKeys.CommitTrailer) ?? false;
        return new ReviewPolicy(mode, Math.Max(1, files), Math.Max(1, lines), trailer);
    }

    private void ReloadRepo()
    {
        var root = _workingDirectory.CurrentPath;
        Repo = ReviewPolicyFile.Read(root);
        Watch(root);
        Update();
    }

    private void Update()
    {
        Effective = ReviewPolicyFile.Merge(Local, Repo);
        PolicyChanged?.Invoke(this, EventArgs.Empty);
    }

    // R8.5: re-read when the file appears, changes or goes away. Watches .paarde/ when it exists,
    // otherwise the project root (not recursively) for .paarde/ being created.
    private void Watch(string root)
    {
        var folder = string.IsNullOrWhiteSpace(root) ? string.Empty : Path.Combine(root, ".paarde");
        var target = Directory.Exists(folder) ? folder : root;
        if (string.Equals(target, _watchedRoot, StringComparison.Ordinal))
        {
            return;
        }

        _watcher?.Dispose();
        _watcher = null;
        _watchedRoot = target;
        if (string.IsNullOrWhiteSpace(target) || !Directory.Exists(target))
        {
            return;
        }

        try
        {
            var filter = target == folder ? "review-policy.json" : ".paarde";
            _watcher = new FileSystemWatcher(target, filter) { IncludeSubdirectories = false, EnableRaisingEvents = true };
            FileSystemEventHandler onChange = (_, _) => _dispatcher.Post(_debounce.Start);
            _watcher.Changed += onChange;
            _watcher.Created += onChange;
            _watcher.Deleted += onChange;
            _watcher.Renamed += (sender, e) => onChange(sender, e);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Couldn't watch {Folder} for review policy changes.", target);
        }
    }
}

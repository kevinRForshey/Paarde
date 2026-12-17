using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/token-optimization R1: one option in the "Save tokens" menu.
public sealed partial class TokenOptimizerOptionViewModel : ObservableObject
{
    private readonly Action<TokenOptimizerOptionViewModel> _onSelectionChanged;

    internal TokenOptimizerOptionViewModel(TokenOptimizer kind, string title, string description, Action<TokenOptimizerOptionViewModel> onSelectionChanged)
    {
        Kind = kind;
        Title = title;
        Description = description;
        _onSelectionChanged = onSelectionChanged;
    }

    public TokenOptimizer Kind { get; }

    public string Title { get; }

    public string Description { get; }

    [ObservableProperty]
    private bool isSelected = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string status = string.Empty;

    [ObservableProperty]
    private bool isFailed;

    public bool HasStatus => Status.Length > 0;

    // Set while loading saved state, so restoring a selection doesn't install anything.
    internal bool SuppressChange { get; set; }

    partial void OnIsSelectedChanged(bool value)
    {
        if (!SuppressChange)
        {
            _onSelectionChanged(this);
        }
    }

    internal void Report(TokenOptimizerOutcome outcome)
    {
        Status = outcome.Message;
        IsFailed = !outcome.Succeeded;
    }
}

// specs/token-optimization R1, R5: the toolbar's "Save tokens" checkbox and its menu of options.
// Ticking the box installs and configures every selected option; unticking undoes what Paarde
// configured. Ticking or unticking an option while the box is on applies just that option.
// Operations run one at a time, in the order the user asked for them.
public sealed partial class TokenSaverViewModel : ObservableObject
{
    private readonly ITokenOptimizationService _service;
    private readonly ILocalSettingsService _settings;
    private readonly IWorkingDirectoryContext _workingDirectory;
    private readonly ILogger<TokenSaverViewModel> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _loading;
    private int _pending;
    private int _started;

    public TokenSaverViewModel(
        ITokenOptimizationService service,
        ILocalSettingsService settings,
        IWorkingDirectoryContext workingDirectory,
        ILogger<TokenSaverViewModel>? logger = null)
    {
        _service = service;
        _settings = settings;
        _workingDirectory = workingDirectory;
        _logger = logger ?? NullLogger<TokenSaverViewModel>.Instance;

        Options =
        [
            new(TokenOptimizer.Headroom, "Headroom",
                "Compresses prompts and tool output through a local proxy. Installs headroom-ai with uv and routes Paarde's prompts through it.",
                OnOptionSelectionChanged),
            new(TokenOptimizer.Rtk, "RTK",
                "Condenses shell command output (git, dotnet, tests, ls…) before Claude reads it. Installs rtk (winget, brew or its install script) and adds its Claude Code hook.",
                OnOptionSelectionChanged),
            new(TokenOptimizer.ContextExclusions, "Skip build output",
                "Stops Claude reading dependency and build folders (node_modules, bin/obj, .venv). Adds Read deny rules to the project's .claude/settings.local.json.",
                OnOptionSelectionChanged),
        ];

        // R4.3: a project opened while the box is on gets the exclusions too.
        _workingDirectory.Changed += OnWorkingDirectoryChanged;
    }

    public ObservableCollection<TokenOptimizerOptionViewModel> Options { get; }

    [ObservableProperty]
    private bool isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool isBusy;

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    private string summary = "Off. Tick to install and turn on the selected optimizations.";

    // Called by each front end's toolbar; only the first call loads. Loading never installs anything.
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        Interlocked.Increment(ref _pending);
        UiTask.Run(_logger, async () =>
        {
            try
            {
                await LoadAsync();
            }
            finally
            {
                Interlocked.Decrement(ref _pending);
            }
        }, "Loading token optimization settings");
    }

    // Restores the box and the selection without installing anything (R5.2).
    public async Task LoadAsync()
    {
        _loading = true;
        try
        {
            var selected = await _settings.ReadSettingAsync<string[]>(TokenOptimizationSettingsKeys.SelectedOptimizers);
            foreach (var option in Options)
            {
                option.SuppressChange = true;
                option.IsSelected = selected is null || selected.Contains(option.Kind.ToString(), StringComparer.Ordinal);
                option.SuppressChange = false;
            }

            IsEnabled = await _settings.ReadSettingAsync<bool?>(TokenOptimizationSettingsKeys.Enabled) ?? false;
            Summary = IsEnabled ? DescribeOn() : "Off. Tick to install and turn on the selected optimizations.";
        }
        finally
        {
            _loading = false;
        }
    }

    // Exposed for tests: completes when every queued operation has finished.
    internal async Task WhenIdleAsync()
    {
        while (Volatile.Read(ref _pending) > 0)
        {
            await Task.Delay(10);
        }
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        Queue(async () =>
        {
            await _settings.SaveSettingAsync(TokenOptimizationSettingsKeys.Enabled, value);
            foreach (var option in Options.Where(option => option.IsSelected))
            {
                await ApplyAsync(option, value);
            }

            Summary = value ? DescribeOn() : "Off. Paarde undid what it had configured; installed tools stay installed.";
        }, value ? "Turning on token optimizations" : "Turning off token optimizations");
    }

    private void OnOptionSelectionChanged(TokenOptimizerOptionViewModel option)
    {
        if (_loading)
        {
            return;
        }

        var on = option.IsSelected;
        Queue(async () =>
        {
            await SaveSelectionAsync();
            if (IsEnabled)
            {
                await ApplyAsync(option, on);
                Summary = DescribeOn();
            }
        }, $"Updating {option.Title}");
    }

    private void OnWorkingDirectoryChanged(string path)
    {
        var exclusions = Options.First(option => option.Kind == TokenOptimizer.ContextExclusions);
        if (!IsEnabled || !exclusions.IsSelected || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Queue(() => ApplyAsync(exclusions, on: true), "Applying folder exclusions to the new project");
    }

    private async Task ApplyAsync(TokenOptimizerOptionViewModel option, bool on)
    {
        option.Status = on ? $"Setting up {option.Title}…" : $"Turning off {option.Title}…";
        option.IsFailed = false;
        var outcome = on
            ? await _service.EnableAsync(option.Kind, _workingDirectory.CurrentPath)
            : await _service.DisableAsync(option.Kind);
        option.Report(outcome);
        if (!outcome.Succeeded)
        {
            _logger.LogWarning("Token optimization {Optimizer} ({State}) failed: {Message}", option.Kind, on ? "on" : "off", outcome.Message);
        }
    }

    private Task SaveSelectionAsync() =>
        _settings.SaveSettingAsync(
            TokenOptimizationSettingsKeys.SelectedOptimizers,
            Options.Where(option => option.IsSelected).Select(option => option.Kind.ToString()).ToArray());

    private string DescribeOn()
    {
        var on = Options.Where(option => option.IsSelected).ToList();
        if (on.Count == 0)
        {
            return "On, but no optimizations are selected.";
        }

        var failed = on.Count(option => option.IsFailed);
        return failed == 0
            ? "On: " + string.Join(", ", on.Select(option => option.Title)) + "."
            : $"On, but {failed} of {on.Count} couldn't be set up. See below.";
    }

    // Serialises operations so a quick on-off-on can't interleave installs (R1.5).
    private void Queue(Func<Task> work, string what)
    {
        Interlocked.Increment(ref _pending);
        UiTask.Run(_logger, async () =>
        {
            await _gate.WaitAsync();
            IsBusy = true;
            try
            {
                await work();
            }
            finally
            {
                IsBusy = Interlocked.Decrement(ref _pending) > 0;
                _gate.Release();
            }
        }, what);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// specs/code-mode T3 (R1.1, R1.3, R2.1–R2.4, R7.2): owns the one active work mode. The mode is
// remembered per project folder under WorkModeSettingsKeys.ModeByFolder; a folder with no entry
// opens in Spec mode. Saves are fire-and-forget with logging, like FlowSettingsKeys.LastSpecByFolder:
// a failed save is logged and the switch still happens.
public sealed class WorkModeService : ObservableObject, IWorkModeService
{
    private readonly ILocalSettingsService _settings;
    private readonly ILogger<WorkModeService> _logger;
    private WorkMode _current = WorkMode.Spec;
    private bool _hasSeenCodeIntro;
    private bool _introLoaded;

    // The open project's key, or null with no project open (R2.3: switching works, nothing is saved).
    private string? _folderKey;

    // Bumped by every Set and every load, so a load that finishes after the user switched, or after
    // another project was opened, doesn't overwrite the newer choice.
    private int _generation;

    // Saves run one after another, so two quick switches can't write the map out of order.
    private Task _lastSave = Task.CompletedTask;

    public WorkModeService(ILocalSettingsService settings, ILogger<WorkModeService>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<WorkModeService>.Instance;
    }

    public WorkMode Current => _current;

    public bool IsCode => _current == WorkMode.Code;

    public bool HasSeenCodeIntro => _hasSeenCodeIntro;

    public event EventHandler<WorkModeChangedEventArgs>? ModeChanged;

    public void Set(WorkMode mode)
    {
        // R1.3: choosing the active mode does nothing, and saves nothing.
        if (mode == _current)
        {
            return;
        }

        _generation++;
        Apply(mode);
        if (_folderKey is { } key)
        {
            _lastSave = SaveModeAfterAsync(_lastSave, key, mode);
        }
    }

    public void Toggle() => Set(IsCode ? WorkMode.Spec : WorkMode.Code);

    public async Task LoadForFolderAsync(string? folder)
    {
        var generation = ++_generation;
        var key = string.IsNullOrWhiteSpace(folder) ? null : FolderKey(folder);
        _folderKey = key;
        await LoadIntroOnceAsync();

        // R2.3: with no project open the current mode stays as it is.
        if (key is null)
        {
            return;
        }

        var saved = await ReadModesAsync();
        if (generation != _generation)
        {
            return;
        }

        // R2.2: restoring isn't a change the user made, so it isn't saved back.
        Apply(saved is not null && saved.TryGetValue(key, out var text) ? Parse(text) : WorkMode.Spec);
    }

    public async Task DismissCodeIntroAsync()
    {
        if (_hasSeenCodeIntro)
        {
            return;
        }

        _hasSeenCodeIntro = true;
        OnPropertyChanged(nameof(HasSeenCodeIntro));
        try
        {
            await _settings.SaveSettingAsync<bool?>(WorkModeSettingsKeys.CodeIntroDismissed, true);
        }
        // Boundary: writes the settings file. Logged; the info bar stays dismissed for this session.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't save that the Code mode intro was dismissed.");
        }
    }

    // The settings key for a project folder: its full path without a trailing separator, case-folded
    // on Windows, so the same folder written two ways shares one entry.
    public static string FolderKey(string folder)
    {
        var full = Path.GetFullPath(folder);
        var rootLength = Path.GetPathRoot(full)?.Length ?? 0;
        if (full.Length > rootLength)
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return OperatingSystem.IsWindows() ? full.ToLowerInvariant() : full;
    }

    // Anything that isn't a known mode name (hand-edited, or from a newer version) means Spec.
    private static WorkMode Parse(string? text) =>
        Enum.TryParse<WorkMode>(text, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : WorkMode.Spec;

    private void Apply(WorkMode mode)
    {
        if (mode == _current)
        {
            return;
        }

        var old = _current;
        _current = mode;
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(IsCode));
        ModeChanged?.Invoke(this, new WorkModeChangedEventArgs(old, mode));
    }

    private async Task LoadIntroOnceAsync()
    {
        if (_introLoaded)
        {
            return;
        }

        _introLoaded = true;
        try
        {
            var dismissed = await _settings.ReadSettingAsync<bool?>(WorkModeSettingsKeys.CodeIntroDismissed);
            if (dismissed == true && !_hasSeenCodeIntro)
            {
                _hasSeenCodeIntro = true;
                OnPropertyChanged(nameof(HasSeenCodeIntro));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogWarning(ex, "Couldn't read whether the Code mode intro was dismissed.");
        }
    }

    private async Task<Dictionary<string, string>?> ReadModesAsync()
    {
        try
        {
            return await _settings.ReadSettingAsync<Dictionary<string, string>>(WorkModeSettingsKeys.ModeByFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogWarning(ex, "Couldn't read the saved work modes; the project opens in Spec mode.");
            return null;
        }
    }

    // Read-modify-write of the whole map, after the previous save. If the map can't be read, nothing
    // is written, so other folders' modes are never wiped.
    private async Task SaveModeAfterAsync(Task previous, string key, WorkMode mode)
    {
        await previous;
        try
        {
            var existing = await _settings.ReadSettingAsync<Dictionary<string, string>>(WorkModeSettingsKeys.ModeByFolder);
            var map = existing is null ? new Dictionary<string, string>() : new Dictionary<string, string>(existing);
            map[key] = mode.ToString();
            await _settings.SaveSettingAsync(WorkModeSettingsKeys.ModeByFolder, map);
        }
        // Boundary: reads and writes the settings file. Logged; the switch has already happened.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't save the work mode for {Folder}.", key);
        }
    }
}

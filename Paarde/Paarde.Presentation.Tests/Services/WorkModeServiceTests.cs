using System.IO;
using Microsoft.Extensions.Logging;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.Services;

// specs/code-mode T3 (R1.1, R1.3, R2.1–R2.4, R7.2, AC-4).
public class WorkModeServiceTests
{
    private static readonly string FolderA = Path.Combine(Path.GetTempPath(), "paarde-workmode-a");
    private static readonly string FolderB = Path.Combine(Path.GetTempPath(), "paarde-workmode-b");

    [Fact]
    public async Task FolderWithNoSavedMode_OpensInSpec()
    {
        var service = new WorkModeService(new FakeSettings());

        await service.LoadForFolderAsync(FolderA);

        Assert.Equal(WorkMode.Spec, service.Current);
        Assert.False(service.IsCode);
    }

    // AC-4: A in Code, B in Spec, across a restart.
    [Fact]
    public async Task ModeIsRememberedPerFolder_AcrossRestarts()
    {
        var settings = new FakeSettings();
        var first = new WorkModeService(settings);
        await first.LoadForFolderAsync(FolderA);
        first.Set(WorkMode.Code);
        await first.LoadForFolderAsync(FolderB);
        Assert.Equal(WorkMode.Spec, first.Current);

        var restarted = new WorkModeService(settings);
        await restarted.LoadForFolderAsync(FolderA);
        Assert.Equal(WorkMode.Code, restarted.Current);
        await restarted.LoadForFolderAsync(FolderB);
        Assert.Equal(WorkMode.Spec, restarted.Current);
        await restarted.LoadForFolderAsync(FolderA);
        Assert.Equal(WorkMode.Code, restarted.Current);
    }

    [Fact]
    public async Task FolderKey_IgnoresTrailingSeparator()
    {
        var settings = new FakeSettings();
        var service = new WorkModeService(settings);
        await service.LoadForFolderAsync(FolderA + Path.DirectorySeparatorChar);
        service.Set(WorkMode.Code);

        var other = new WorkModeService(settings);
        await other.LoadForFolderAsync(FolderA);

        Assert.Equal(WorkMode.Code, other.Current);
    }

    // R1.3: choosing the active mode does nothing.
    [Fact]
    public async Task SetToCurrentMode_RaisesNothingAndSavesNothing()
    {
        var settings = new FakeSettings();
        var service = new WorkModeService(settings);
        await service.LoadForFolderAsync(FolderA);
        var raised = 0;
        var properties = new List<string?>();
        service.ModeChanged += (_, _) => raised++;
        service.PropertyChanged += (_, e) => properties.Add(e.PropertyName);

        service.Set(WorkMode.Spec);

        Assert.Equal(0, raised);
        Assert.Empty(properties);
        Assert.Empty(settings.SavedKeys);
    }

    [Fact]
    public async Task Set_RaisesModeChangedAndPropertiesAndSaves()
    {
        var settings = new FakeSettings();
        var service = new WorkModeService(settings);
        await service.LoadForFolderAsync(FolderA);
        WorkModeChangedEventArgs? args = null;
        var properties = new List<string?>();
        service.ModeChanged += (_, e) => args = e;
        service.PropertyChanged += (_, e) => properties.Add(e.PropertyName);

        service.Set(WorkMode.Code);

        Assert.NotNull(args);
        Assert.Equal(WorkMode.Spec, args!.OldMode);
        Assert.Equal(WorkMode.Code, args.NewMode);
        Assert.Contains(nameof(IWorkModeService.Current), properties);
        Assert.Contains(nameof(IWorkModeService.IsCode), properties);
        Assert.True(service.IsCode);
        Assert.Equal([WorkModeSettingsKeys.ModeByFolder], settings.SavedKeys);
        var saved = Assert.IsType<Dictionary<string, string>>(settings.Values[WorkModeSettingsKeys.ModeByFolder]);
        Assert.Equal("Code", saved[WorkModeService.FolderKey(FolderA)]);
    }

    [Fact]
    public async Task Toggle_FlipsBetweenTheTwoModes()
    {
        var service = new WorkModeService(new FakeSettings());
        await service.LoadForFolderAsync(FolderA);

        service.Toggle();
        Assert.Equal(WorkMode.Code, service.Current);
        service.Toggle();
        Assert.Equal(WorkMode.Spec, service.Current);
    }

    [Fact]
    public async Task LoadingASavedMode_RaisesModeChangedButDoesNotSave()
    {
        var settings = new FakeSettings();
        settings.Values[WorkModeSettingsKeys.ModeByFolder] = new Dictionary<string, string>
        {
            [WorkModeService.FolderKey(FolderA)] = "Code",
        };
        var service = new WorkModeService(settings);
        WorkModeChangedEventArgs? args = null;
        service.ModeChanged += (_, e) => args = e;

        await service.LoadForFolderAsync(FolderA);

        Assert.Equal(WorkMode.Code, service.Current);
        Assert.Equal(WorkMode.Code, args?.NewMode);
        Assert.Empty(settings.SavedKeys);
    }

    [Theory]
    [InlineData("Banana")]
    [InlineData("7")]
    [InlineData("")]
    public async Task UnknownSavedValue_OpensInSpec(string value)
    {
        var settings = new FakeSettings();
        settings.Values[WorkModeSettingsKeys.ModeByFolder] = new Dictionary<string, string>
        {
            [WorkModeService.FolderKey(FolderA)] = value,
        };
        var service = new WorkModeService(settings);

        await service.LoadForFolderAsync(FolderA);

        Assert.Equal(WorkMode.Spec, service.Current);
    }

    // R2.4: the removed Interface.Mode key is never read or written.
    [Fact]
    public async Task LegacyInterfaceModeKey_IsNeverReadOrWritten()
    {
        var settings = new FakeSettings();
        settings.Values["Interface.Mode"] = "Code";
        var service = new WorkModeService(settings);

        await service.LoadForFolderAsync(FolderA);
        Assert.Equal(WorkMode.Spec, service.Current);
        service.Set(WorkMode.Code);
        service.Set(WorkMode.Spec);
        await service.DismissCodeIntroAsync();

        Assert.DoesNotContain("Interface.Mode", settings.Reads);
        Assert.DoesNotContain("Interface.Mode", settings.SavedKeys);
        Assert.Equal("Code", settings.Values["Interface.Mode"]);
        Assert.NotEqual("Interface.Mode", WorkModeSettingsKeys.ModeByFolder);
        Assert.NotEqual("Interface.Mode", WorkModeSettingsKeys.CodeIntroDismissed);
    }

    [Fact]
    public async Task SaveFailure_IsLoggedAndTheSwitchStillHappens()
    {
        var settings = new FakeSettings { FailSaves = true };
        var logger = new RecordingLogger();
        var service = new WorkModeService(settings, logger);
        await service.LoadForFolderAsync(FolderA);

        service.Set(WorkMode.Code);

        Assert.Equal(WorkMode.Code, service.Current);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Exception is IOException);
    }

    [Fact]
    public async Task UnreadableSettings_AreLoggedAndTheProjectOpensInSpec()
    {
        var settings = new FakeSettings { FailReads = true };
        var logger = new RecordingLogger();
        var service = new WorkModeService(settings, logger);

        await service.LoadForFolderAsync(FolderA);

        Assert.Equal(WorkMode.Spec, service.Current);
        Assert.False(service.HasSeenCodeIntro);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Exception is IOException);
    }

    // R2.3: no project open: switching works, nothing is saved, and the mode isn't reset.
    [Fact]
    public async Task NoProjectOpen_SwitchWorksAndNothingIsSaved()
    {
        var settings = new FakeSettings();
        var service = new WorkModeService(settings);
        await service.LoadForFolderAsync(null);

        service.Set(WorkMode.Code);
        await service.LoadForFolderAsync("  ");

        Assert.Equal(WorkMode.Code, service.Current);
        Assert.Empty(settings.SavedKeys);
    }

    [Fact]
    public async Task SwitchDuringLoad_WinsOverTheLoadedMode()
    {
        var settings = new FakeSettings { ReadGate = new TaskCompletionSource() };
        var service = new WorkModeService(settings);

        var load = service.LoadForFolderAsync(FolderA);
        service.Set(WorkMode.Code);
        settings.ReadGate.SetResult();
        await load;

        Assert.Equal(WorkMode.Code, service.Current);
    }

    [Fact]
    public async Task LoadForAnEarlierFolder_IsIgnoredOnceAnotherFolderLoads()
    {
        var settings = new FakeSettings { ReadGate = new TaskCompletionSource() };
        settings.Values[WorkModeSettingsKeys.ModeByFolder] = new Dictionary<string, string>
        {
            [WorkModeService.FolderKey(FolderA)] = "Code",
        };
        var service = new WorkModeService(settings);

        var loadA = service.LoadForFolderAsync(FolderA);
        var loadB = service.LoadForFolderAsync(FolderB);
        settings.ReadGate.SetResult();
        await Task.WhenAll(loadA, loadB);

        Assert.Equal(WorkMode.Spec, service.Current);
    }

    // R7.2: the intro info bar is shown until dismissed, and stays dismissed after a restart.
    [Fact]
    public async Task CodeIntro_StaysDismissedAcrossRestarts()
    {
        var settings = new FakeSettings();
        var service = new WorkModeService(settings);
        await service.LoadForFolderAsync(null);
        Assert.False(service.HasSeenCodeIntro);
        var properties = new List<string?>();
        service.PropertyChanged += (_, e) => properties.Add(e.PropertyName);

        await service.DismissCodeIntroAsync();

        Assert.True(service.HasSeenCodeIntro);
        Assert.Contains(nameof(IWorkModeService.HasSeenCodeIntro), properties);
        Assert.True(settings.Values[WorkModeSettingsKeys.CodeIntroDismissed] is true);

        var restarted = new WorkModeService(settings);
        await restarted.LoadForFolderAsync(FolderA);
        Assert.True(restarted.HasSeenCodeIntro);
    }

    private sealed class FakeSettings : ILocalSettingsService
    {
        public Dictionary<string, object?> Values { get; } = [];

        public List<string> Reads { get; } = [];

        public List<string> SavedKeys { get; } = [];

        public bool FailSaves { get; init; }

        public bool FailReads { get; init; }

        // When set, reads of the mode map wait for it, so a test can act while a load is in flight.
        public TaskCompletionSource? ReadGate { get; init; }

        public async Task<T?> ReadSettingAsync<T>(string key)
        {
            Reads.Add(key);
            if (ReadGate is { } gate && key == WorkModeSettingsKeys.ModeByFolder)
            {
                await gate.Task;
            }

            if (FailReads)
            {
                throw new IOException("settings unreadable");
            }

            return Values.TryGetValue(key, out var value) && value is not null ? (T)value : default;
        }

        public Task SaveSettingAsync<T>(string key, T value)
        {
            if (FailSaves)
            {
                throw new IOException("disk full");
            }

            SavedKeys.Add(key);
            Values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveSettingAsync(string key)
        {
            Values.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingLogger : ILogger<WorkModeService>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception));
    }
}

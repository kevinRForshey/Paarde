using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Paarde.Avalonia.Views;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/sdd-workflow T31 (NFR-1, NFR-4): boots the real App headlessly (Skia, so the pages really
// lay out and draw) against a throwaway settings folder and a small demo project with one spec.
// Avalonia allows one Application per process, so every render test shares this session through
// the "Flow render" collection.
public sealed class FlowRenderSession : IDisposable
{
    private static readonly BindingErrorSink Sink = new();
    private static string _root = "";

    public FlowRenderSession()
    {
        _root = Path.Combine(Path.GetTempPath(), "paarde-render-" + Guid.NewGuid().ToString("N"));
        ProjectFolder = Path.Combine(_root, "project");
        WriteDemoProject(ProjectFolder);

        // App's host reads LocalSettingsOptions from the environment when it's built.
        // PAARDE_RENDER_APPDATA keeps the settings in a folder of the caller's that outlives the session,
        // so a second test process starts over the same settings: a real restart (code-mode T26).
        var appData = Environment.GetEnvironmentVariable("PAARDE_RENDER_APPDATA");
        Environment.SetEnvironmentVariable("LocalSettingsOptions__ApplicationDataFolder",
            string.IsNullOrEmpty(appData) ? Path.Combine(_root, "appdata") : appData);
        // A dedicated UI thread: Avalonia binds its dispatcher to the thread that sets it up, and
        // that thread then runs the main loop until the session ends.
        var ready = new TaskCompletionSource();
        _uiThread = new Thread(() =>
        {
            try
            {
                BuildAvaloniaApp().SetupWithoutStarting();
                ready.SetResult();
            }
            catch (Exception ex)
            {
                ready.SetException(ex);
                return;
            }

            Dispatcher.UIThread.MainLoop(_stop.Token);
        })
        { IsBackground = true, Name = "Avalonia UI (tests)" };
        _uiThread.Start();
        ready.Task.GetAwaiter().GetResult();
    }

    private readonly Thread _uiThread;
    private readonly CancellationTokenSource _stop = new();

    // Runs the test body on the UI thread and waits for all of it, async parts included.
    public Task RunAsync(Func<Task> body) => Dispatcher.UIThread.InvokeAsync(body);

    public string ProjectFolder { get; }

    public ShellView Shell { get; private set; } = null!;

    public IReadOnlyList<string> BindingErrors => Sink.Errors;

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .AfterSetup(_ => Logger.Sink = Sink);

    // Shows the shell in a window the way App does on desktop, then runs App's startup
    // (theme, session restore, flow resume) that the desktop lifetime would normally trigger.
    public async Task StartShellAsync()
    {
        if (Shell is not null)
        {
            return;
        }

        Shell = App.GetService<ShellView>();
        var window = new MainWindow { Content = Shell, Width = 1400, Height = 900 };
        typeof(App).GetProperty(nameof(App.MainWindow), BindingFlags.Static | BindingFlags.Public)!.SetValue(null, window);
        window.Show();
        typeof(App).GetMethod("InitializeThemeAndNavigate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Application.Current, null);
        await SettleAsync();
    }

    // Lets queued UI work, async continuations and a few render passes run.
    public static async Task SettleAsync(int passes = 6)
    {
        for (var i = 0; i < passes; i++)
        {
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    public void ClearBindingErrors() => Sink.Clear();

    // Set PAARDE_RENDER_SHOTS to a folder to get a PNG of the window at each checkpoint, for
    // looking at the pages on a machine with no display.
    public void SaveScreenshot(string name, Window? of = null)
    {
        var folder = Environment.GetEnvironmentVariable("PAARDE_RENDER_SHOTS");
        if (string.IsNullOrEmpty(folder) || (of ?? Shell?.GetVisualRoot()) is not Window window)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var file = string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-'));
        window.CaptureRenderedFrame()?.Save(Path.Combine(folder, $"{++_shot:00}-{file}.png"));
    }

    private int _shot;

    public void Dispose()
    {
        Dispatcher.UIThread.Post(_stop.Cancel);
        _uiThread.Join(TimeSpan.FromSeconds(5));
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static void WriteDemoProject(string folder)
    {
        var spec = Path.Combine(folder, "specs", "todo");
        Directory.CreateDirectory(spec);
        File.WriteAllText(Path.Combine(folder, "README.md"), "# Todo\n");
        File.WriteAllText(Path.Combine(spec, "requirements.md"), "# Requirements\n\n## R1 Add\n\n- **R1.1** Users can add a todo.\n");
        File.WriteAllText(Path.Combine(spec, "design.md"), "# Design\n\nA list in a JSON file.\n");
        File.WriteAllText(Path.Combine(spec, "tasks.md"),
            "# Tasks\n\n- [ ] T1 Add item command _(R1.1)_\n- [ ] T2 List items\n  - [ ] T2.1 Show done marker\n- [x] T3 Project skeleton\n");
    }

    private sealed class BindingErrorSink : ILogSink
    {
        private readonly List<string> _errors = [];

        public IReadOnlyList<string> Errors
        {
            get
            {
                lock (_errors)
                {
                    return [.. _errors];
                }
            }
        }

        public void Clear()
        {
            lock (_errors)
            {
                _errors.Clear();
            }
        }

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area == LogArea.Binding;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Add(source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
            Add(source, messageTemplate, propertyValues);

        private void Add(object? source, string template, object?[] values)
        {
            var text = $"{source?.GetType().Name}: {template} [{string.Join(", ", values)}]";
            lock (_errors)
            {
                _errors.Add(text);
            }
        }
    }
}

[CollectionDefinition("Flow render")]
public sealed class FlowRenderCollection : ICollectionFixture<FlowRenderSession>;

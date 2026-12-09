using Microsoft.Extensions.Logging;

using Paarde.Presentation.Helpers;
using Paarde.WinUI.Contracts.Services;
using Paarde.WinUI.Services;

using Serilog.Core;
using Serilog.Events;

namespace Paarde.WinUI.Helpers;

// The Windows CI job's smoke test: `Paarde.WinUI.exe --smoke` starts the real app, opens every
// page PageService knows, then exits 0, or 1 if a page didn't open or anything was logged at
// Error or above (XAML parse failures and unhandled UI-thread exceptions both end up there).
// It's the WinUI counterpart of Paarde.Avalonia.RenderTests; WinUI has no headless mode.
internal static class SmokeRun
{
    public const string Flag = "--smoke";

    // Long enough for a page's Loaded handlers and first async load to run and log a failure.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    public static bool Requested { get; } =
        Environment.GetCommandLineArgs().Contains(Flag, StringComparer.OrdinalIgnoreCase);

    public static ErrorCounter Errors { get; } = new();

    public static void Start(IFrameNavigationService navigation, IPageService pages, ILogger logger) =>
        UiTask.Run(logger, () => RunAsync(navigation, pages, logger), "run the smoke test");

    private static async Task RunAsync(IFrameNavigationService navigation, IPageService pages, ILogger logger)
    {
        var failures = new List<string>();
        await Task.Delay(SettleTime);

        foreach (var key in ((PageService)pages).PageKeys)
        {
            var before = Errors.Count;
            var opened = OpenPage(navigation, pages, key, logger);
            await Task.Delay(SettleTime);

            if (!opened)
            {
                failures.Add($"{key}: didn't open");
            }
            else if (Errors.Count > before)
            {
                failures.Add($"{key}: {Errors.Count - before} error(s) logged");
            }
            else
            {
                logger.LogInformation("Smoke: {Page} opened.", key);
            }
        }

        if (Errors.Count > 0 && failures.Count == 0)
        {
            failures.Add($"{Errors.Count} error(s) logged during startup");
        }

        foreach (var failure in failures)
        {
            logger.LogError("Smoke failed: {Failure}", failure);
        }

        logger.LogInformation("Smoke finished: {Count} problem(s).", failures.Count);

        App.MainWindow?.Close();
        Environment.Exit(failures.Count == 0 ? 0 : 1);
    }

    private static bool OpenPage(IFrameNavigationService navigation, IPageService pages, string key, ILogger logger)
    {
        try
        {
            // NavigateTo returns false for the page already showing; that still counts as open.
            return navigation.NavigateTo(key) || navigation.Frame?.Content?.GetType() == pages.GetPageType(key);
        }
        // Boundary: a page constructor or XAML load throws whatever it throws; the smoke run records it as a failure.
        catch (Exception ex)
        {
            logger.LogError(ex, "Smoke: navigating to {Page} threw.", key);
            return false;
        }
    }

    public sealed class ErrorCounter : ILogEventSink
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Level >= LogEventLevel.Error)
            {
                Interlocked.Increment(ref _count);
            }
        }
    }
}

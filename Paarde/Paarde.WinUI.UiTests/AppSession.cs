using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace Paarde.WinUI.UiTests;

// One running Paarde.WinUI.exe with its own settings folder, so a test never reads or writes the
// user's real settings. The folder is seeded with a small project as the saved working directory.
public class AppSession : IDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    // LF endings and no BOM, so a test can compare the saved bytes exactly.
    public const string SpecText = "# ToDo\n\nSome notes that must survive a save.\n\n- [ ] First task\n- [ ] Second task\n";

    // specs/spec-todo SF-13: a plan written as plain lists, in a subfolder so it ranks after TODO.md.
    public const string PlanText = "# Plan\n\n1. Foundation step\n   - Plain sub-step\n2. Polish step\n";

    private readonly Application _application;
    private readonly UIA3Automation _automation = new();

    public AppSession()
        : this(null)
    {
    }

    // configure can add files to the data folder and settings to LocalSettings.json (values in
    // LocalSettingsService's format, see SettingValue) before the app starts.
    protected AppSession(Action<AppSession, Dictionary<string, string>>? configure)
    {
        DataFolder = Directory.CreateTempSubdirectory("PaardeUiTests_").FullName;
        ProjectFolder = Directory.CreateDirectory(Path.Combine(DataFolder, "project")).FullName;

        File.WriteAllText(Path.Combine(ProjectFolder, "Sample.cs"), "namespace Sample;\n\npublic class Greeter\n{\n}\n");
        File.WriteAllText(Path.Combine(ProjectFolder, "notes.md"), "# Notes\n");

        // A root TODO.md is a spec SpecFileDiscovery finds, so the ToDo page opens it on its
        // own and its toolbar and tree are there to check, not just the empty state.
        SpecPath = Path.Combine(ProjectFolder, "TODO.md");
        File.WriteAllText(SpecPath, SpecText);
        PlanPath = Path.Combine(Directory.CreateDirectory(Path.Combine(ProjectFolder, "docs")).FullName, "plan.md");
        File.WriteAllText(PlanPath, PlanText);

        var settings = new Dictionary<string, string>
        {
            ["SavedWorkingDirectory"] = SettingValue(ProjectFolder),
        };
        configure?.Invoke(this, settings);
        File.WriteAllText(Path.Combine(DataFolder, "LocalSettings.json"), JsonSerializer.Serialize(settings));

        var startInfo = new ProcessStartInfo(FindExecutable())
        {
            UseShellExecute = false,
            WorkingDirectory = ProjectFolder,
        };
        startInfo.Environment["LocalSettingsOptions__ApplicationDataFolder"] = DataFolder;
        // The app starts with no project open unless told to reopen the saved one (SessionSettings).
        startInfo.Environment["LocalSettingsOptions__ReopenLastProject"] = "true";

        _application = Application.Launch(startInfo);
        Window = _application.GetMainWindow(_automation, DefaultTimeout)
            ?? throw new InvalidOperationException("Paarde.WinUI started but its main window never appeared.");

        SetWindowSize(1280, 800);
    }

    public string DataFolder { get; }

    public string ProjectFolder { get; }

    public string SpecPath { get; }

    public string PlanPath { get; }

    public Window Window { get; }

    public ConditionFactory By => _automation.ConditionFactory;

    // LocalSettingsService's format: each value is itself a JSON string.
    public static string SettingValue<T>(T value) => JsonSerializer.Serialize(value);

    public bool HasExited => _application.HasExited;

    // specs/passenger-style-shell T24: there's no NavigationView any more. Each old page is
    // reached the way a user reaches it in the workbench: a strip button opens its tool window
    // (Project, Spec files, Terminal), and History and Settings open as centre tabs.
    public void NavigateTo(string pageName)
    {
        if (HasExited)
        {
            throw new InvalidOperationException("Paarde.WinUI has exited (crashed?), so an earlier test left nothing to drive.");
        }

        switch (pageName)
        {
            case "Explorer":
                OpenToolWindow("Project");
                break;
            case "ToDo":
                OpenSpecTaskEditor();
                break;
            case "Terminal":
                OpenToolWindow("Terminal");
                break;
            case "History":
                ToggleStripButton("History");
                WaitForSelectedTab("History");
                break;
            case "Settings":
                WaitFor(() => FindButton("Settings"), "the toolbar's Settings button").Patterns.Invoke.Pattern.Invoke();
                WaitForSelectedTab("Settings");
                break;
            default:
                throw new ArgumentException($"No way to reach \"{pageName}\" in the workbench.", nameof(pageName));
        }

        // Let the page finish its Loaded work (settings reads, tree building) before it's inspected.
        Thread.Sleep(750);
    }

    public AutomationElement? FindButton(string name) =>
        Window.FindFirstDescendant(By.ByControlType(ControlType.Button).And(By.ByName(name)));

    // A strip button's name is the tool window's title, then ", <badge>" when it has one.
    public AutomationElement? FindStripButton(string title) =>
        Window.FindAllDescendants(By.ByControlType(ControlType.Button))
            .FirstOrDefault(b => b.Patterns.Toggle.IsSupported
                && b.Properties.Name.ValueOrDefault is { } name
                && (name == title || name.StartsWith(title + ", ", StringComparison.Ordinal)));

    public static bool IsOn(AutomationElement toggle) =>
        toggle.Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On;

    public void ToggleStripButton(string title) =>
        WaitFor(() => FindStripButton(title), $"the \"{title}\" strip button").Patterns.Toggle.Pattern.Toggle();

    // Opens a tool window unless it's open already (a strip button toggles, R2.3).
    public void OpenToolWindow(string title)
    {
        var button = WaitFor(() => FindStripButton(title), $"the \"{title}\" strip button");
        if (!IsOn(button))
        {
            button.Patterns.Toggle.Pattern.Toggle();
        }

        WaitFor(() => FindStripButton(title) is { } b && IsOn(b) ? b : null, $"the \"{title}\" tool window to open");
    }

    public void CloseToolWindow(string title)
    {
        var button = WaitFor(() => FindStripButton(title), $"the \"{title}\" strip button");
        if (IsOn(button))
        {
            button.Patterns.Toggle.Pattern.Toggle();
        }

        WaitFor(() => FindStripButton(title) is { } b && !IsOn(b) ? b : null, $"the \"{title}\" tool window to close");
    }

    public AutomationElement? FindTab(string name) =>
        Window.FindFirstDescendant(By.ByControlType(ControlType.TabItem).And(By.ByName(name)));

    public AutomationElement WaitForSelectedTab(string name) =>
        WaitFor(
            () => FindTab(name) is { } tab && tab.Patterns.SelectionItem.Pattern.IsSelected.Value ? tab : null,
            () => $"the \"{name}\" tab to be selected; tabs: "
                + string.Join(", ", Window.FindAllDescendants(By.ByControlType(ControlType.TabItem)).Select(t => $"\"{t.Properties.Name.ValueOrDefault}\"")));

    // R5.3: a spec file chosen in the Spec files tool window opens the task editor in the step tab.
    // Choosing is a click (ItemInvoked); selecting a row only follows the editor.
    private void OpenSpecTaskEditor()
    {
        if (Window.FindFirstDescendant(By.ByAutomationId("ItemsTree")) == null)
        {
            OpenToolWindow("Spec files");
            var tree = WaitFor(
                // Only the tool window's tree is there: the task editor, which has its own, isn't open yet.
                () => Window.FindFirstDescendant(By.ByAutomationId("SpecFilesTree")),
                "the Spec files tool window's tree");
            var todo = WaitFor(
                () => tree.FindFirstDescendant(By.ByControlType(ControlType.TreeItem).And(By.ByName("TODO.md"))),
                "TODO.md in the Spec files tool window");
            BringToFront();
            todo.Click();
            WaitFor(() => Window.FindFirstDescendant(By.ByAutomationId("ItemsTree")), "the task editor after choosing TODO.md");
        }

        // Give the editor the room the old ToDo page had. On CI's 1024x768 screen a docked side
        // window and the bottom panel (an earlier test leaves Terminal open) squeeze the step tab
        // until the checklist tree realizes no rows under its heading. The page has its own
        // Spec files tree, so the tests still find SpecFilesTree with the tool window shut.
        CloseToolWindow("Spec files");
        foreach (var bottom in new[] { "Terminal", "Build", "Run", "Problems" })
        {
            if (FindStripButton(bottom) is { } button && IsOn(button))
            {
                CloseToolWindow(bottom);
            }
        }
    }

    // For a timeout message: where an element is on screen and how big.
    public string DescribeBounds(string automationId) =>
        Window.FindFirstDescendant(By.ByAutomationId(automationId)) is { } element
            ? $"{automationId} at {element.BoundingRectangle}"
            : $"no {automationId}";

    // Keyboard input goes to whatever window is in front, so never send it unless that's this app.
    public void BringToFront()
    {
        Window.SetForeground();

        var handle = Window.Properties.NativeWindowHandle.Value;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (GetForegroundWindow() != handle)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException("Paarde isn't the foreground window, so no keys were sent. Leave the desktop alone while UI tests run.");
            }

            Thread.Sleep(100);
            Window.SetForeground();
        }
    }

    // A file the app may be saving right now: null while it's locked, so a WaitFor just polls again
    // rather than failing on the sharing violation.
    public static string? TryReadText(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: false);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return null;
        }
    }

    // Serilog's default file template writes the level as [ERR]/[FTL]. Read shared: the app still
    // has the file open.
    public IReadOnlyList<string> LoggedErrors()
    {
        var logFolder = Path.Combine(DataFolder, "Logs");
        if (!Directory.Exists(logFolder))
        {
            return [];
        }

        var errors = new List<string>();
        foreach (var logFile in Directory.GetFiles(logFolder, "winui-log-*.txt"))
        {
            using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            errors.AddRange(reader.ReadToEnd().Split('\n').Where(line => line.Contains("[ERR]") || line.Contains("[FTL]")).Select(line => line.TrimEnd()));
        }

        return errors;
    }

    public static T WaitFor<T>(Func<T?> find, string description, TimeSpan? timeout = null)
        where T : class =>
        WaitFor(find, () => description, timeout);

    // describe runs only on timeout, so it can report what was there instead.
    public static T WaitFor<T>(Func<T?> find, Func<string> describe, TimeSpan? timeout = null)
        where T : class
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (true)
        {
            try
            {
                if (find() is { } found)
                {
                    return found;
                }
            }
            catch (COMException)
            {
                // The element went away mid-query (e.g. a page being replaced); try again.
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Timed out waiting for {describe()}.");
            }

            Thread.Sleep(100);
        }
    }

    public void Dispose()
    {
        if (!_application.HasExited)
        {
            // A normal close, so the app stops its language servers and terminals itself.
            _application.Close();
            if (!WaitForExit(TimeSpan.FromSeconds(10)))
            {
                _application.Kill();
            }
        }

        _application.Dispose();
        _automation.Dispose();

        // CI sets this so a failed run can print what the app logged before the folder goes.
        var keepLogsIn = Environment.GetEnvironmentVariable("PAARDE_UITEST_LOGS");
        var logFolder = Path.Combine(DataFolder, "Logs");
        if (!string.IsNullOrEmpty(keepLogsIn) && Directory.Exists(logFolder))
        {
            var target = Directory.CreateDirectory(Path.Combine(keepLogsIn, $"{GetType().Name}-{Path.GetFileName(DataFolder)}")).FullName;
            foreach (var logFile in Directory.GetFiles(logFolder))
            {
                File.Copy(logFile, Path.Combine(target, Path.GetFileName(logFile)), overwrite: true);
            }
        }

        // WebView2's helper processes can hold files for a moment after the app exits.
        for (var attempt = 0; attempt < 10 && Directory.Exists(DataFolder); attempt++)
        {
            try
            {
                Directory.Delete(DataFolder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }

    private bool WaitForExit(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!_application.HasExited && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(100);
        }

        return _application.HasExited;
    }

    // A fixed size in device-independent pixels, so the layout checks don't depend on the screen.
    private void SetWindowSize(int width, int height)
    {
        var handle = Window.Properties.NativeWindowHandle.Value;
        var scale = GetDpiForWindow(handle) / 96.0;
        // CI's desktop is 1024x768, smaller than the size asked for: fit the window on the screen,
        // or UI Automation reports controls past its clipped right edge.
        var pixelWidth = Math.Min((int)(width * scale), GetSystemMetrics(SmCxScreen));
        var pixelHeight = Math.Min((int)(height * scale), GetSystemMetrics(SmCyScreen) - 40);
        MoveWindow(handle, 0, 0, pixelWidth, pixelHeight, true);
        Thread.Sleep(500);
    }

    // PAARDE_WINUI_EXE overrides; otherwise the newest build next to this test project, matching
    // its configuration (Debug/Release).
    private static string FindExecutable()
    {
        var overridePath = Environment.GetEnvironmentVariable("PAARDE_WINUI_EXE");
        if (!string.IsNullOrEmpty(overridePath))
        {
            return overridePath;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Paarde.WinUI")))
        {
            directory = directory.Parent;
        }

        var binFolder = directory == null ? null : Path.Combine(directory.FullName, "Paarde.WinUI", "bin");
        var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}") ? "Release" : "Debug";

        var executable = binFolder == null || !Directory.Exists(binFolder)
            ? null
            : Directory.GetFiles(binFolder, "Paarde.WinUI.exe", SearchOption.AllDirectories)
                .Where(path => path.Contains($"{Path.DirectorySeparatorChar}{configuration}{Path.DirectorySeparatorChar}"))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

        return executable ?? throw new FileNotFoundException(
            $"No {configuration} build of Paarde.WinUI.exe was found. Build Paarde.Windows.slnx, or set PAARDE_WINUI_EXE.");
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveWindow(nint hwnd, int x, int y, int width, int height, [MarshalAs(UnmanagedType.Bool)] bool repaint);
}

using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

using Paarde.Presentation.Strings;
using Paarde.WinUI.Views;
using Paarde.WinUI.Views.Workbench;

using Windows.Graphics;

namespace Paarde.WinUI;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        Title = "AppDisplayName".Resolve();

        // specs/passenger-style-shell R1.1 (T23): the toolbar band is the title bar. The system
        // keeps drawing its caption buttons over the band's right end, on the band's colour.
        var titleBar = AppWindow.TitleBar;
        titleBar.ExtendsContentIntoTitleBar = true;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = Colors.White;
        titleBar.ButtonInactiveForegroundColor = ColorHelper.FromArgb(0xB0, 0xFF, 0xFF, 0xFF);
        titleBar.ButtonHoverBackgroundColor = ColorHelper.FromArgb(0x30, 0xFF, 0xFF, 0xFF);
        titleBar.ButtonHoverForegroundColor = Colors.White;
        titleBar.ButtonPressedBackgroundColor = ColorHelper.FromArgb(0x50, 0xFF, 0xFF, 0xFF);
        titleBar.ButtonPressedForegroundColor = Colors.White;

        // Same starting size as Paarde.Avalonia's MainWindow (AppWindow sizes are physical pixels).
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(1200 * scale), (int)(800 * scale)));
    }

    public void SetShell(ShellView shell)
    {
        ShellHost.Content = shell;
        var toolbar = shell.ToolbarView;
        toolbar.SizeChanged += (_, _) => UpdateTitleBarRegions(toolbar);
        foreach (var region in toolbar.InteractiveRegions)
        {
            region.SizeChanged += (_, _) => UpdateTitleBarRegions(toolbar);
        }

        toolbar.Loaded += (_, _) => UpdateTitleBarRegions(toolbar);
    }

    // R1.1: the band drags the window (and a double-click maximizes, which the system does for a
    // caption region); its buttons, stepper and run group stay clickable. Regions are physical
    // pixels, so DIPs are scaled by the XamlRoot's rasterization scale.
    private void UpdateTitleBarRegions(MainToolbar toolbar)
    {
        if (toolbar.XamlRoot is not { } root || toolbar.ActualWidth <= 0)
        {
            return;
        }

        var scale = root.RasterizationScale;
        toolbar.CaptionInset = AppWindow.TitleBar.RightInset > 0 ? AppWindow.TitleBar.RightInset / scale : 138;

        var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        source.SetRegionRects(NonClientRegionKind.Caption, [ToPhysical(toolbar, scale)]);
        source.SetRegionRects(
            NonClientRegionKind.Passthrough,
            toolbar.InteractiveRegions.Where(r => r.ActualWidth > 0).Select(r => ToPhysical(r, scale)).ToArray());
    }

    private static RectInt32 ToPhysical(FrameworkElement element, double scale)
    {
        var bounds = element.TransformToVisual(null).TransformBounds(
            new Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
        return new RectInt32(
            (int)Math.Round(bounds.X * scale),
            (int)Math.Round(bounds.Y * scale),
            (int)Math.Round(bounds.Width * scale),
            (int)Math.Round(bounds.Height * scale));
    }

    // Off by default - called once at startup
    // with whatever was saved, and again live from SettingsViewModel when toggled. Same fallback order
    // as Paarde.Avalonia: Acrylic, then Mica, then a solid background. Acrylic first because it
    // blurs the windows behind the app; Mica only tints from the wallpaper, which in Dark theme
    // was a 1-2 RGB-value difference - the toggle looked like it did nothing.
    public void ApplyTransparency(bool enabled)
    {
        SystemBackdrop = !enabled ? null
            : DesktopAcrylicController.IsSupported() ? new DesktopAcrylicBackdrop()
            : MicaController.IsSupported() ? new MicaBackdrop()
            : null;

        SolidBackground.Visibility = SystemBackdrop is null ? Visibility.Visible : Visibility.Collapsed;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}

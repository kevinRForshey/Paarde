using Avalonia.Controls;
using Avalonia.Media;

using Paarde.Presentation.Strings;

namespace Paarde.Avalonia.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // specs/passenger-style-shell §11: Avalonia can't extend the client area into the title bar
        // on Linux, so there the system keeps its title bar and the main toolbar is the first row
        // under it.
        if (OperatingSystem.IsLinux())
        {
            ExtendClientAreaToDecorationsHint = false;
        }

        Title = "AppDisplayName".Resolve();
    }

    // Off by default (see AppearanceSettingsKeys) - called once at
    // startup with whatever was saved, and again live from SettingsViewModel when toggled.
    // Background only needs to go transparent when the backdrop hint is actually in play; without
    // it, a transparent Background would just show the desktop through an unfilled window, so
    // disabling clears the local value and lets the theme's own Window background style apply.
    // AcrylicBlur before Mica: Acrylic blurs the windows behind the app, while Mica only tints from
    // the wallpaper and is barely visible in Dark theme.
    public void ApplyTransparency(bool enabled)
    {
        if (enabled)
        {
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Mica, WindowTransparencyLevel.None];
            Background = Brushes.Transparent;
        }
        else
        {
            TransparencyLevelHint = [WindowTransparencyLevel.None];
            ClearValue(BackgroundProperty);
        }
    }
}

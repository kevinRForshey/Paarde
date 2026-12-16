using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.Logging;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Readiness;

namespace Paarde.Avalonia.Views;

public partial class MainView : UserControl
{
    public MainViewModel ViewModel
    {
        get;
    }

    public MainView()
    {
        ViewModel = App.GetService<MainViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }

    // specs/ease-of-use R1.2: Copy login command. The clipboard is a view concern.
    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if ((sender as Control)?.DataContext is ReadinessRowViewModel { CopyText: { } text }
                && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
            }
        }
        // Boundary: a clipboard failure isn't worth an error on the page.
        catch (Exception ex)
        {
            App.GetService<ILogger<MainView>>().LogWarning(ex, "Copying the login command failed.");
        }
    }

    // R1.2: How to install opens the install page in the browser.
    private async void OnLinkClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if ((sender as Control)?.DataContext is ReadinessRowViewModel { LinkUrl: { } url }
                && TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
            {
                await launcher.LaunchUriAsync(new Uri(url));
            }
        }
        // Boundary: no browser to open isn't worth an error on the page.
        catch (Exception ex)
        {
            App.GetService<ILogger<MainView>>().LogWarning(ex, "Opening the install page failed.");
        }
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Paarde.WinUI.Helpers;

public static class FrameExtensions
{
    public static object? GetPageViewModel(this Frame frame) => frame?.Content?.GetType().GetProperty("ViewModel")?.GetValue(frame.Content, null);

    // specs/passenger-style-shell T23: a tool page's view hosted in a centre tab rather than a frame.
    public static object? GetPageViewModel(this FrameworkElement view) => view.GetType().GetProperty("ViewModel")?.GetValue(view, null);
}

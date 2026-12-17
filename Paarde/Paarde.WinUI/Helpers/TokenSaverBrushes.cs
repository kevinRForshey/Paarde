using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Paarde.WinUI.Helpers;

// specs/token-optimization R1: a failed option's status line uses the theme's critical colour.
public static class TokenSaverBrushes
{
    public static Brush StatusBrush(bool isFailed) =>
        (Brush)Application.Current.Resources[isFailed ? "SystemFillColorCriticalBrush" : "TextFillColorSecondaryBrush"];
}

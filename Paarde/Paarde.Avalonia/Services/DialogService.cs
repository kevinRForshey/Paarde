
using FluentAvalonia.UI.Controls;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Avalonia.Services;

public class DialogService : IDialogService
{
    public async Task<bool> ConfirmAsync(string title, string message, string confirmButtonText, string cancelButtonText)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirmButtonText,
            CloseButtonText = cancelButtonText,
            // The destructive choice (discard edits) should never be the one Enter/default-focus
            // picks by accident.
            DefaultButton = ContentDialogButton.Close,
        };

        var result = await ShowAsync(dialog);

        return result == ContentDialogResult.Primary;
    }

    public async Task InfoAsync(string title, string message, string closeButtonText)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            CloseButtonText = closeButtonText,
        };

        await ShowAsync(dialog);
    }

    // The app has one window, App.MainWindow, so dialogs are shown on it. Passing it explicitly
    // (rather than letting ShowAsync() find it through the desktop lifetime) also lets the headless
    // render tests answer real dialogs (specs/code-mode T26).
    private static Task<ContentDialogResult> ShowAsync(ContentDialog dialog) =>
        App.MainWindow is { } window ? dialog.ShowAsync(window) : dialog.ShowAsync();
}

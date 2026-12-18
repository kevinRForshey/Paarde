using System.ComponentModel;
using FluentAvalonia.UI.Controls;
using Paarde.Avalonia.Views;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Avalonia.Services;

// specs/spec-closed-loop T27 (R4.7): the Close dialog. The primary button is enabled once every open
// item has a note; Cancel leaves the spec open.
public sealed class CloseSpecDialog : ICloseSpecDialog
{
    public const string CloseText = "Close with exceptions";

    public static ContentDialog Create(VerifySpecViewModel verify)
    {
        var dialog = new ContentDialog
        {
            Title = "Close the spec with exceptions",
            Content = new CloseSpecView { DataContext = verify },
            PrimaryButtonText = CloseText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = verify.ExceptionsBlockedReason is null,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 720d;

        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VerifySpecViewModel.ExceptionsBlockedReason))
            {
                dialog.IsPrimaryButtonEnabled = verify.ExceptionsBlockedReason is null;
            }
        }

        // The view model outlives the dialog, so unhook when it closes.
        verify.PropertyChanged += OnChanged;
        dialog.Closed += (_, _) => verify.PropertyChanged -= OnChanged;
        return dialog;
    }

    public async Task<bool> ShowAsync(VerifySpecViewModel verify) =>
        await Create(verify).ShowAsync() == ContentDialogResult.Primary;
}

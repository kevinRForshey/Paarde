using FluentAvalonia.UI.Controls;
using Paarde.Avalonia.Views;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Avalonia.Services;

// specs/spec-closed-loop T13 (R3.4): the Impact dialog. The primary button reopens the ticked tasks
// and approves ("Approve" when none is ticked), the secondary approves without reopening, and Close
// cancels the approval.
public sealed class ChangeImpactDialog : IChangeImpactDialog
{
    public const string ApproveOnlyText = "Approve without reopening";

    public static ContentDialog Create(ChangeImpactViewModel impact)
    {
        var dialog = new ContentDialog
        {
            Title = "Requirements changed since approval",
            Content = new ChangeImpactView { DataContext = impact },
            PrimaryButtonText = impact.ReopenButtonText,
            SecondaryButtonText = impact.HasTasks ? ApproveOnlyText : string.Empty,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        // FluentAvalonia caps a dialog at 548 px, which cuts "Reopen 3 tasks and approve" short.
        dialog.Resources["ContentDialogMaxWidth"] = 720d;

        // The dialog and the view model live and die together, so this needn't be unhooked.
        impact.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChangeImpactViewModel.ReopenButtonText))
            {
                dialog.PrimaryButtonText = impact.ReopenButtonText;
            }
        };
        return dialog;
    }

    public async Task<ChangeImpactOutcome> ShowAsync(ChangeImpactViewModel impact) =>
        await Create(impact).ShowAsync() switch
        {
            ContentDialogResult.Primary => impact.SelectedCount > 0 ? ChangeImpactOutcome.ReopenAndApprove : ChangeImpactOutcome.ApproveOnly,
            ContentDialogResult.Secondary => ChangeImpactOutcome.ApproveOnly,
            _ => ChangeImpactOutcome.Cancel,
        };
}

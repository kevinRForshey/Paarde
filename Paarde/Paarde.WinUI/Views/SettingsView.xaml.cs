using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Core.Models;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

public sealed partial class SettingsView : Page
{
    public SettingsViewModel ViewModel
    {
        get;
    }

    public SettingsView()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        InitializeComponent();
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e) =>
        ViewModel.SwitchThemeCommand.Execute(ParseTag<AppTheme>(sender));

    private void OnRunnerKindChecked(object sender, RoutedEventArgs e) =>
        ViewModel.SelectedRunnerKind = ParseTag<LlmRunnerKind>(sender);

    // specs/enforced-code-review W1. A Click handler rather than Command: the button's IsEnabled
    // follows CanCreateProjectPolicy, and a bound Command would override it with CanExecute.
    private void OnCreateProjectPolicyClick(object sender, RoutedEventArgs e) =>
        ViewModel.CodeReview?.CreateProjectPolicyCommand.Execute(null);

    // NumberBox reports NaN when the box is cleared; keep the last valid value instead.
    private void OnLargeFileThresholdChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (ViewModel.CodeReview is { } review && !double.IsNaN(args.NewValue))
        {
            review.LargeFileThreshold = (int)args.NewValue;
        }
    }

    private void OnLargeLineThresholdChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (ViewModel.CodeReview is { } review && !double.IsNaN(args.NewValue))
        {
            review.LargeLineThreshold = (int)args.NewValue;
        }
    }

    private static T ParseTag<T>(object sender)
        where T : struct, Enum => Enum.Parse<T>((string)((FrameworkElement)sender).Tag);
}

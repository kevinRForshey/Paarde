using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// The guided flow's Build step - port of Paarde.Avalonia's BuildStepView.
public sealed partial class BuildStepView : Page
{
    public BuildStepViewModel ViewModel
    {
        get;
    }

    public BuildStepView()
    {
        ViewModel = App.GetService<BuildStepViewModel>();
        InitializeComponent();
        SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
    }

    // Below this width the code review moves above the changes instead of beside them (same as
    // Paarde.Avalonia's BuildStepView).
    public const double NarrowWidth = 900;

    private void ApplyWidth(double width)
    {
        var narrow = width < NarrowWidth;
        Grid.SetColumn(CodeReviewHost, 0);
        Grid.SetColumnSpan(CodeReviewHost, narrow ? 2 : 1);
        Grid.SetRow(CodeReviewHost, 0);
        Grid.SetRowSpan(CodeReviewHost, narrow ? 1 : 2);
        CodeReviewHost.Width = narrow ? double.NaN : 360;
        CodeReviewHost.MaxHeight = narrow ? 360 : double.PositiveInfinity;
        CodeReviewHost.Margin = narrow ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 12, 0);
        Grid.SetColumn(ChangesHost, narrow ? 0 : 1);
        Grid.SetColumnSpan(ChangesHost, narrow ? 2 : 1);
        Grid.SetRow(ChangesHost, narrow ? 1 : 0);
        Grid.SetRowSpan(ChangesHost, narrow ? 1 : 2);
    }

    // Keep the newest agent output in view while it runs.
    private void OnOutputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectionStart = box.Text.Length;
        }
    }
}

using Avalonia.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// The guided flow's Build step page (request, live agent output, and the proposed changes).
public partial class BuildStepView : UserControl
{
    public BuildStepViewModel ViewModel
    {
        get;
    }

    public BuildStepView()
    {
        ViewModel = App.GetService<BuildStepViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
        SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
    }

    // Below this width the code review moves above the changes instead of beside them.
    public const double NarrowWidth = 900;

    public void ApplyWidth(double width)
    {
        var host = this.FindControl<ContentControl>("CodeReviewHost")!;
        var changes = this.FindControl<ContentControl>("ChangesHost")!;
        var narrow = width < NarrowWidth;
        Grid.SetColumn(host, 0);
        Grid.SetColumnSpan(host, narrow ? 2 : 1);
        Grid.SetRow(host, 0);
        Grid.SetRowSpan(host, narrow ? 1 : 2);
        host.Width = narrow ? double.NaN : 360;
        host.MaxHeight = narrow ? 360 : double.PositiveInfinity;
        host.Margin = narrow ? new global::Avalonia.Thickness(0, 0, 0, 12) : new global::Avalonia.Thickness(0, 0, 12, 0);
        Grid.SetColumn(changes, narrow ? 0 : 1);
        Grid.SetColumnSpan(changes, narrow ? 2 : 1);
        Grid.SetRow(changes, narrow ? 1 : 0);
        Grid.SetRowSpan(changes, narrow ? 1 : 2);
    }

    private void OnOutputTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.CaretIndex = box.Text?.Length ?? 0;
        }
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.Views.Review;

public partial class ReviewQuestionControl : UserControl
{
    public ReviewQuestionControl()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
    }

    // Moves focus to the answers, for "Answer to approve" and Next unreviewed.
    public void FocusAnswers()
    {
        if (!this.FindControl<ListBox>("OptionList")!.Focus())
        {
            Focus();
        }
    }

    // R3.6: 1–4 pick an answer, Enter submits it.
    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ReviewQuestionViewModel vm || e.Source is TextBox)
        {
            return;
        }

        var index = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            _ => -1,
        };
        if (index >= 0)
        {
            vm.Choose(index);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && vm.SubmitCommand.CanExecute(null))
        {
            vm.SubmitCommand.Execute(null);
            e.Handled = true;
        }
    }
}

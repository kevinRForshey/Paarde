using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.Views.Review;

public partial class ReviewQuizControl : UserControl
{
    public ReviewQuizControl()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
    }

    // Moves focus to the answers, for "Answer N questions to approve" and Next unreviewed.
    public void FocusAnswers()
    {
        if (!this.FindControl<ListBox>("OptionList")!.Focus())
        {
            Focus();
        }
    }

    // specs/clean-flow-ui R4.11: 1–4 pick an answer; Enter checks it, and Enter again goes next.
    private async void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        try
        {
            await HandleKeyAsync(e);
        }
        // Boundary: an async event handler. Grading and drawing report their own problems on the card.
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            System.Diagnostics.Debug.WriteLine($"Quiz key handling failed: {ex.Message}");
        }
    }

    private async Task HandleKeyAsync(KeyEventArgs e)
    {
        if (DataContext is not ReviewQuizViewModel vm || e.Source is TextBox)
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
            vm.Question.Choose(index);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter || e.Source is Button)
        {
            return;
        }

        e.Handled = true;
        var wasAnswered = vm.CanGoNext;
        await vm.PrimaryActionAsync();

        // After Next, focus goes back to the new question's answers.
        if (wasAnswered)
        {
            FocusAnswers();
        }
    }
}

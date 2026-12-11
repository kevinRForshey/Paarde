using Avalonia.Controls;
using Avalonia.Threading;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.Views.Review;

public partial class SpecApprovalCheckControl : UserControl
{
    private SpecApprovalCheckViewModel? _check;

    public SpecApprovalCheckControl()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_check is not null)
            {
                _check.FocusRequested -= OnFocusRequested;
            }

            _check = DataContext as SpecApprovalCheckViewModel;
            if (_check is not null)
            {
                _check.FocusRequested += OnFocusRequested;
            }
        };
    }

    // "Answer N questions to approve": bring the quiz into view and put focus on its answers.
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            this.FindControl<ReviewQuizControl>("Quiz")!.FocusAnswers();
        });
}

using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels.Review;

namespace Paarde.WinUI.Views.Review;

public sealed partial class SpecApprovalCheckControl : UserControl
{
    public SpecApprovalCheckControl()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (ReferenceEquals(ViewModel, DataContext))
            {
                return;
            }

            if (ViewModel is not null)
            {
                ViewModel.FocusRequested -= OnFocusRequested;
            }

            ViewModel = DataContext as SpecApprovalCheckViewModel;
            if (ViewModel is not null)
            {
                ViewModel.FocusRequested += OnFocusRequested;
            }

            Bindings.Update();
        };

        Loaded += (_, _) =>
        {
            if (ViewModel is not null)
            {
                ViewModel.FocusRequested -= OnFocusRequested;
                ViewModel.FocusRequested += OnFocusRequested;
            }
        };

        Unloaded += (_, _) =>
        {
            if (ViewModel is not null)
            {
                ViewModel.FocusRequested -= OnFocusRequested;
            }
        };
    }

    // Mirrors DataContext for x:Bind (see ReviewPanelControl).
    public SpecApprovalCheckViewModel? ViewModel { get; private set; }

    // "Answer to approve": bring the question into view and put focus on its answers.
    private void OnFocusRequested(object? sender, EventArgs e) =>
        DispatcherQueue.TryEnqueue(Question.FocusAnswers);
}

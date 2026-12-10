using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Paarde.Presentation.ViewModels.Review;

using Windows.System;

namespace Paarde.WinUI.Views.Review;

public sealed partial class ReviewQuestionControl : UserControl
{
    public ReviewQuestionControl()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(ViewModel, DataContext))
            {
                ViewModel = DataContext as ReviewQuestionViewModel;
                Bindings.Update();
            }
        };

        PreviewKeyDown += OnPreviewKeyDown;
    }

    // Mirrors DataContext for x:Bind (see ReviewPanelControl).
    public ReviewQuestionViewModel? ViewModel { get; private set; }

    // Moves focus to the answers, for "Answer to approve" and Next to review.
    public void FocusAnswers()
    {
        OptionList.StartBringIntoView();
        if (!OptionList.Focus(FocusState.Programmatic))
        {
            Focus(FocusState.Programmatic);
        }
    }

    // R3.6: 1-4 pick an answer, Enter submits it.
    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel is not { } vm || e.OriginalSource is TextBox)
        {
            return;
        }

        var index = e.Key switch
        {
            VirtualKey.Number1 or VirtualKey.NumberPad1 => 0,
            VirtualKey.Number2 or VirtualKey.NumberPad2 => 1,
            VirtualKey.Number3 or VirtualKey.NumberPad3 => 2,
            VirtualKey.Number4 or VirtualKey.NumberPad4 => 3,
            _ => -1,
        };
        if (index >= 0)
        {
            vm.Choose(index);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter && e.OriginalSource is not Button && vm.SubmitCommand.CanExecute(null))
        {
            vm.SubmitCommand.Execute(null);
            e.Handled = true;
        }
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Paarde.Core.ViewModels;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Tutorial;

namespace Paarde.WinUI.Views;

public sealed partial class ReviewFileDetailControl : UserControl
{
    // The hosting ReviewPanelControl's TutorialViewModel, found once this control is in the
    // visual tree (DataContext is usually assigned before that, so the first RebuildSteps from
    // DataContextChanged can't see it yet) and reused when the template recycles this instance for
    // a different file.
    private TutorialViewModel? _owner;

    // The steps and which one Previous/Next point at (shared with Avalonia).
    private readonly ReviewStepNavigator _navigator = new();

    public ProposedFileChangeViewModel? ViewModel { get; private set; }

    public ReviewFileDetailControl()
    {
        InitializeComponent();

        StepsList.ItemsSource = _navigator.Steps;
        DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(ViewModel, DataContext))
            {
                ViewModel = DataContext as ProposedFileChangeViewModel;
                Bindings.Update();
                RebuildSteps();
            }
        };

        // Loaded is WinUI's earliest point the ancestor walk can succeed (Avalonia used
        // AttachedToVisualTree). T8.4.5: the pending step jump is applied after RebuildSteps has
        // populated Steps for the jump's target file.
        Loaded += (_, _) =>
        {
            _owner ??= FindAncestor<ReviewPanelControl>()?.ViewModel;
            RebuildSteps();
            ApplyPendingStepTarget();
        };
    }

    private T? FindAncestor<T>()
        where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is T match)
            {
                return match;
            }
        }

        return null;
    }

    private void RebuildSteps()
    {
        _navigator.Load(ViewModel is { } file && _owner is { } owner ? owner.CreateSteps(file) : []);
        RefreshStepNavigation();
    }

    // Scrolls to the step a TutorialJumpRequest targeted, if any.
    private void ApplyPendingStepTarget()
    {
        if (_owner?.TakePendingStepTarget() is { } target && _navigator.GoTo(target))
        {
            ShowCurrentStep();
        }
    }

    private void OnPreviousStepButtonClick(object sender, RoutedEventArgs e)
    {
        if (_navigator.GoPrevious())
        {
            ShowCurrentStep();
        }
    }

    private void OnNextStepButtonClick(object sender, RoutedEventArgs e)
    {
        if (_navigator.GoNext())
        {
            ShowCurrentStep();
        }
    }

    private void ShowCurrentStep()
    {
        RefreshStepNavigation();
        StepsList.ScrollIntoView(_navigator.Steps[_navigator.CurrentIndex], ScrollIntoViewAlignment.Leading);
    }

    // No step-navigation UI at all for a file with no steps; otherwise keeps the buttons, the
    // "Step X of Y" label and the progress bar in sync with the navigator.
    private void RefreshStepNavigation()
    {
        StepNavigationPanel.Visibility = _navigator.HasSteps ? Visibility.Visible : Visibility.Collapsed;
        if (!_navigator.HasSteps)
        {
            return;
        }

        PreviousStepButton.IsEnabled = _navigator.CanGoPrevious;
        NextStepButton.IsEnabled = _navigator.CanGoNext;
        StepNavigationLabel.Text = _navigator.Label;
        StepProgressBar.Maximum = _navigator.Steps.Count;
        StepProgressBar.Value = _navigator.Position;
    }
}

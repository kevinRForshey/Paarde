using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Paarde.Core.ViewModels;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Tutorial;

namespace Paarde.Avalonia.Views;

public partial class ReviewFileDetailControl : UserControl
{
    // Cached once this control is attached to its host's visual tree (DataContext is
    // typically assigned before that, so FindAncestorOfType in RebuildSteps itself would miss it on
    // this control's very first materialization) and reused by every later RebuildSteps - e.g. when
    // Selected switches to a different file and the DataTemplate recycles this same instance.
    private TutorialViewModel? _owner;

    // The steps and which one Previous/Next point at (shared with WinUI).
    private readonly ReviewStepNavigator _navigator = new();

    public ReviewFileDetailControl()
    {
        InitializeComponent();

        StepsItemsControl.ItemsSource = _navigator.Steps;
        DataContextChanged += (_, _) => RebuildSteps();

        // AttachedToVisualTree (rather than Loaded) is the earliest point FindAncestorOfType
        // can succeed - re-running RebuildSteps here covers this control's first materialization,
        // where DataContextChanged above already fired while it was still unattached and _owner was
        // still null.
        AttachedToVisualTree += (_, _) =>
        {
            // ReviewPanelControl's DataContext is bound directly to AssistantPanel.Review
            // (a TutorialViewModel) - unlike TutorialView, there's no .ViewModel property to go
            // through, so the owner is just that DataContext.
            _owner ??= this.FindAncestorOfType<ReviewPanelControl>()?.DataContext as TutorialViewModel;
            RebuildSteps();
        };

        // Applied once this control is attached to its host's visual tree, by which point
        // RebuildSteps (above) has already populated Steps for the jump's target file.
        Loaded += (_, _) => ApplyPendingStepTarget();
    }

    private void RebuildSteps()
    {
        _navigator.Load(DataContext is ProposedFileChangeViewModel file && _owner is { } owner ? owner.CreateSteps(file) : []);
        RefreshStepNavigation();
    }

    // Scrolls to the step a TutorialJumpRequest targeted, if any.
    private void ApplyPendingStepTarget()
    {
        if ((this.FindAncestorOfType<ReviewPanelControl>()?.DataContext as TutorialViewModel)?.TakePendingStepTarget() is { } target
            && _navigator.GoTo(target))
        {
            ShowCurrentStep();
        }
    }

    private void OnPreviousStepButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_navigator.GoPrevious())
        {
            ShowCurrentStep();
        }
    }

    private void OnNextStepButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_navigator.GoNext())
        {
            ShowCurrentStep();
        }
    }

    private void ShowCurrentStep()
    {
        RefreshStepNavigation();
        StepsItemsControl.ScrollIntoView(_navigator.CurrentIndex);
    }

    // No step-navigation UI at all for a file with no steps; otherwise keeps the buttons, the
    // "Step X of Y" label and the progress bar in sync with the navigator.
    private void RefreshStepNavigation()
    {
        StepNavigationPanel.IsVisible = _navigator.HasSteps;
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

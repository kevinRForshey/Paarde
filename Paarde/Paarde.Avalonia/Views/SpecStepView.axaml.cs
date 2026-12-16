using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Paarde.Avalonia.Controls;
using Paarde.Core.Review;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Avalonia.Views;

// The guided flow's Spec step page.
public partial class SpecStepView : UserControl
{
    // specs/clean-flow-ui R4.10: from this width the review card sits beside the document.
    public const double WideQuizWidth = 1200;

    // specs/ease-of-use T17: below this the planning options stack.
    public const double StackedPlanningWidth = 900;

    // specs/passenger-style-shell R10.4: below this the picker row can't hold the picker, the three
    // phases and + New spec, so the phases move under the picker.
    public const double StackedPickerWidth = 780;

    private SpecApprovalCheckViewModel? _check;

    public SpecStepViewModel ViewModel
    {
        get;
    }

    public SpecStepView()
    {
        ViewModel = App.GetService<SpecStepViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            UpdateReviewCard();
            this.FindControl<ItemsControl>("PlanningOptions")!.Classes.Set("planning-stacked", Bounds.Width < StackedPlanningWidth);
            this.FindControl<Grid>("PickerRow")!.Classes.Set("stacked", Bounds.Width < StackedPickerWidth);
        };
        AttachedToVisualTree += (_, _) =>
        {
            ViewModel.PropertyChanged += OnViewModelChanged;
            UpdateReviewCard();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelChanged;
            Track(null);
        };
    }

    // The footer's label changes whenever the selected phase's quiz appears, passes or goes away.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e) => UpdateReviewCard();

    private void UpdateReviewCard()
    {
        var check = ViewModel.Workspace?.SelectedPhase.ApprovalCheck;
        Track(check);
        this.FindControl<StackPanel>("PageColumn")!.Classes.Set("quiz-wide", check is not null && Bounds.Width >= WideQuizWidth);
    }

    private void Track(SpecApprovalCheckViewModel? check)
    {
        if (ReferenceEquals(check, _check))
        {
            return;
        }

        if (_check is not null)
        {
            _check.Quiz.Question.ShowLinesRequested -= OnShowLines;
        }

        _check = check;
        if (_check is not null)
        {
            _check.Quiz.Question.ShowLinesRequested += OnShowLines;
        }
    }

    // R4.5: Show in document. Question lines are 1-based; the document's are 0-based.
    private void OnShowLines(object? sender, ReviewQuestion question) =>
        this.GetVisualDescendants().OfType<MarkdownDocumentView>()
            .FirstOrDefault(d => d.Name == "PhaseDocument" && d.IsEffectivelyVisible)
            ?.ScrollToLines(question.StartLine - 1, question.EndLine - 1);
}

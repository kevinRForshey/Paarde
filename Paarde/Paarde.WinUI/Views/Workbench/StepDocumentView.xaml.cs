using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Animation;

using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class StepDocumentView : UserControl
{
    public StepDocumentView()
    {
        FlowGuide = App.GetService<FlowGuideViewModel>();
        FlowFooter = App.GetService<FlowFooterViewModel>();
        InitializeComponent();

        FlowFooter.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FlowFooterViewModel.PrimaryPulse) && FlowFooter.PrimaryPulse)
            {
                PulseFlowPrimary();
            }
        };
    }

    public FlowGuideViewModel FlowGuide
    {
        get;
    }

    public FlowFooterViewModel FlowFooter
    {
        get;
    }

    // The flow's navigation frame; ShellView hands it to the navigation service.
    public Frame Frame => NavigationFrame;

    // No auto-advance: when a step's work is done its button turns into "Continue →" and grows and
    // shrinks a few times to draw the eye (Avalonia: the Button.flow-primary.pulse style).
    private void PulseFlowPrimary()
    {
        var storyboard = new Storyboard { RepeatBehavior = new RepeatBehavior(4), AutoReverse = true };
        foreach (var property in new[] { "ScaleX", "ScaleY" })
        {
            var animation = new DoubleAnimation
            {
                To = 1.06,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Storyboard.SetTarget(animation, FlowPrimaryScale);
            Storyboard.SetTargetProperty(animation, property);
            storyboard.Children.Add(animation);
        }

        storyboard.Begin();
    }

    private void OnWhyThisStepClick(object sender, RoutedEventArgs e) =>
        FlyoutBase.ShowAttachedFlyout((FrameworkElement)sender);
}

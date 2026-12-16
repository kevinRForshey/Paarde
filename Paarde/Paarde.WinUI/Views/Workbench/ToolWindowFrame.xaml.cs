using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using VirtualKey = Windows.System.VirtualKey;

namespace Paarde.WinUI.Views.Workbench;

// WinUI counterpart of Paarde.Avalonia's Controls/ToolWindowFrame (T23). A UserControl rather than
// a templated control, so its parts are plain named elements; the window's content goes in Body.
public sealed partial class ToolWindowFrame : UserControl
{
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(string), typeof(ToolWindowFrame), new PropertyMetadata(null, OnHeaderChanged));

    public static readonly DependencyProperty HeaderContentProperty = DependencyProperty.Register(
        nameof(HeaderContent), typeof(object), typeof(ToolWindowFrame),
        new PropertyMetadata(null, (d, e) => ((ToolWindowFrame)d).HeaderPresenter.Content = e.NewValue));

    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(object), typeof(ToolWindowFrame),
        new PropertyMetadata(null, (d, e) => ((ToolWindowFrame)d).BodyPresenter.Content = e.NewValue));

    public static readonly DependencyProperty OptionsMenuProperty = DependencyProperty.Register(
        nameof(OptionsMenu), typeof(FlyoutBase), typeof(ToolWindowFrame), new PropertyMetadata(null, OnOptionsMenuChanged));

    public static readonly DependencyProperty HideCommandProperty = DependencyProperty.Register(
        nameof(HideCommand), typeof(ICommand), typeof(ToolWindowFrame),
        new PropertyMetadata(null, OnHideCommandChanged));

    public ToolWindowFrame()
    {
        InitializeComponent();
        AutomationProperties.SetName(HideButton, "Hide panel");
    }

    public string? Header
    {
        get => (string?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }

    public object? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    public FlyoutBase? OptionsMenu
    {
        get => (FlyoutBase?)GetValue(OptionsMenuProperty);
        set => SetValue(OptionsMenuProperty, value);
    }

    public ICommand? HideCommand
    {
        get => (ICommand?)GetValue(HideCommandProperty);
        set => SetValue(HideCommandProperty, value);
    }

    // R3.1: Esc hands the keyboard back to the centre; the window stays open.
    public event EventHandler? EscapePressed;

    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var frame = (ToolWindowFrame)d;
        var header = e.NewValue as string;
        frame.HeaderText.Text = header ?? string.Empty;
        frame.HeaderText.Visibility = string.IsNullOrEmpty(header) ? Visibility.Collapsed : Visibility.Visible;
        // The bottom panel has tabs in place of a title.
        AutomationProperties.SetName(frame.HideButton, string.IsNullOrEmpty(header) ? "Hide panel" : $"Hide {header}");
    }

    private static void OnHideCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var frame = (ToolWindowFrame)d;
        frame.HideButton.Command = e.NewValue as ICommand;
        frame.HideButton.Visibility = e.NewValue is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OnOptionsMenuChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var frame = (ToolWindowFrame)d;
        frame.OptionsButton.Flyout = e.NewValue as FlyoutBase;
        frame.OptionsButton.Visibility = e.NewValue is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Bubbling, so a text box or list that uses Esc itself (and marks it handled) keeps it.
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!e.Handled && e.Key == VirtualKey.Escape)
        {
            EscapePressed?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }
}

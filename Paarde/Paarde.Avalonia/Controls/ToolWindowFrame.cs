using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Paarde.Avalonia.Controls;

// specs/passenger-style-shell R3.1, R3.4: every tool window's frame. A bold title, an optional
// header slot (a view switcher), an optional ⋮ options menu and the — hide button, with the
// window's content below. Esc anywhere inside raises EscapePressed, which the shell answers by
// moving focus back to the centre; the window stays open.
public class ToolWindowFrame : ContentControl
{
    public static readonly StyledProperty<string?> HeaderProperty =
        AvaloniaProperty.Register<ToolWindowFrame, string?>(nameof(Header));

    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<ToolWindowFrame, object?>(nameof(HeaderContent));

    public static readonly StyledProperty<FlyoutBase?> OptionsMenuProperty =
        AvaloniaProperty.Register<ToolWindowFrame, FlyoutBase?>(nameof(OptionsMenu));

    public static readonly StyledProperty<ICommand?> HideCommandProperty =
        AvaloniaProperty.Register<ToolWindowFrame, ICommand?>(nameof(HideCommand));

    public static readonly RoutedEvent<RoutedEventArgs> EscapePressedEvent =
        RoutedEvent.Register<ToolWindowFrame, RoutedEventArgs>(nameof(EscapePressed), RoutingStrategies.Bubble);

    public string? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }

    public FlyoutBase? OptionsMenu
    {
        get => GetValue(OptionsMenuProperty);
        set => SetValue(OptionsMenuProperty, value);
    }

    public ICommand? HideCommand
    {
        get => GetValue(HideCommandProperty);
        set => SetValue(HideCommandProperty, value);
    }

    public event EventHandler<RoutedEventArgs>? EscapePressed
    {
        add => AddHandler(EscapePressedEvent, value);
        remove => RemoveHandler(EscapePressedEvent, value);
    }

    // Bubbling, so a text box or list that uses Esc itself (and marks it handled) keeps it.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            RaiseEvent(new RoutedEventArgs(EscapePressedEvent, this));
            e.Handled = true;
        }
    }
}

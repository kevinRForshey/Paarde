using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;

namespace Paarde.Avalonia.Services;

// After a button or menu click, the window shows a busy cursor until the click's work is done: an
// async command until it finishes, anything else until the UI has caught up (the next step drawn).
// So a slow click (Fix it, Save my work, a step change) visibly says it's working instead of
// looking ignored. Installed once at startup as class handlers, so every button gets it.
public static class BusyCursor
{
    private static readonly Dictionary<TopLevel, (int Count, Cursor? Previous)> Active = [];
    private static Cursor? _busy;

    public static void Install()
    {
        // Button raises Click before it runs its Command, so the cursor changes first.
        Button.ClickEvent.AddClassHandler<Button>((button, e) => OnClick(button, button.Command, e), RoutingStrategies.Bubble, handledEventsToo: true);
        MenuItem.ClickEvent.AddClassHandler<MenuItem>((item, e) => OnClick(item, item.Command, e), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static void OnClick(Control control, ICommand? command, RoutedEventArgs e)
    {
        // Ignore the click bubbling through an outer button, and toggles (checkboxes, switches):
        // they're instant, and a flashing cursor on every tick would be noise.
        if (!ReferenceEquals(e.Source, control) || control is ToggleButton || TopLevel.GetTopLevel(control) is not { } top)
        {
            return;
        }

        // A menu item lives in a popup that closes now; show the cursor on its window.
        if (top is PopupRoot { ParentTopLevel: { } parent })
        {
            top = parent;
        }

        var token = Begin(top);

        // Background runs after the command has started and the frame has been laid out and drawn.
        Dispatcher.UIThread.Post(() => EndWhenDone(command, token), DispatcherPriority.Background);
    }

    private static void EndWhenDone(ICommand? command, IDisposable token)
    {
        if (command is IAsyncRelayCommand { IsRunning: true } running)
        {
            PropertyChangedEventHandler? handler = null;
            handler = (_, args) =>
            {
                if (args.PropertyName == nameof(IAsyncRelayCommand.IsRunning) && !running.IsRunning)
                {
                    running.PropertyChanged -= handler;
                    Dispatcher.UIThread.Post(token.Dispose);
                }
            };
            running.PropertyChanged += handler;
            return;
        }

        token.Dispose();
    }

    private static IDisposable Begin(TopLevel top)
    {
        // AppStarting (pointer with a spinner): busy, but the window still takes clicks (Stop).
        _busy ??= new Cursor(StandardCursorType.AppStarting);
        if (Active.TryGetValue(top, out var entry))
        {
            Active[top] = (entry.Count + 1, entry.Previous);
        }
        else
        {
            Active[top] = (1, top.Cursor);
            top.Cursor = _busy;
        }

        return new Token(top);
    }

    private static void End(TopLevel top)
    {
        if (!Active.TryGetValue(top, out var entry))
        {
            return;
        }

        if (entry.Count > 1)
        {
            Active[top] = (entry.Count - 1, entry.Previous);
            return;
        }

        Active.Remove(top);
        top.Cursor = entry.Previous;
    }

    private sealed class Token(TopLevel top) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                End(top);
            }
        }
    }
}

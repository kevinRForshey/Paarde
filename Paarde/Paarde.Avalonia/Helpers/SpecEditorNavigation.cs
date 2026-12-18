using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Avalonia.Helpers;

// specs/spec-closed-loop R1.2: moves a phase editor's caret to the line a Check finding names.
// Set FollowsPhase on the editor TextBox. It listens to whichever SpecPhaseViewModel is its
// DataContext while it's in the visual tree, so a template reused for another phase follows it.
public static class SpecEditorNavigation
{
    public static readonly AttachedProperty<bool> FollowsPhaseProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("FollowsPhase", typeof(SpecEditorNavigation));

    private static readonly AttachedProperty<SpecPhaseViewModel?> TrackedProperty =
        AvaloniaProperty.RegisterAttached<TextBox, SpecPhaseViewModel?>("Tracked", typeof(SpecEditorNavigation));

    private static readonly AttachedProperty<EventHandler<int>?> HandlerProperty =
        AvaloniaProperty.RegisterAttached<TextBox, EventHandler<int>?>("Handler", typeof(SpecEditorNavigation));

    static SpecEditorNavigation()
    {
        FollowsPhaseProperty.Changed.AddClassHandler<TextBox>(OnFollowsPhaseChanged);
    }

    public static void SetFollowsPhase(TextBox editor, bool value) => editor.SetValue(FollowsPhaseProperty, value);

    public static bool GetFollowsPhase(TextBox editor) => editor.GetValue(FollowsPhaseProperty);

    // The 0-based start and the length (without line ending) of a 1-based line; the last line when
    // the text is shorter.
    public static (int Start, int Length) LineSpan(string text, int line)
    {
        var start = 0;
        for (var current = 1; current < line; current++)
        {
            var next = text.IndexOf('\n', start);
            if (next < 0)
            {
                break;
            }

            start = next + 1;
        }

        var end = text.IndexOf('\n', start);
        end = end < 0 ? text.Length : end;
        if (end > start && text[end - 1] == '\r')
        {
            end--;
        }

        return (start, end - start);
    }

    private static void OnFollowsPhaseChanged(TextBox editor, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        editor.AttachedToVisualTree += (_, _) => Track(editor);
        editor.DetachedFromVisualTree += (_, _) => Untrack(editor);
        editor.DataContextChanged += (_, _) =>
        {
            if (IsInTree(editor))
            {
                Track(editor);
            }
        };
        if (IsInTree(editor))
        {
            Track(editor);
        }
    }

    private static bool IsInTree(TextBox editor) => TopLevel.GetTopLevel(editor) is not null;

    private static void Track(TextBox editor)
    {
        var phase = editor.DataContext as SpecPhaseViewModel;
        if (ReferenceEquals(phase, editor.GetValue(TrackedProperty)))
        {
            return;
        }

        Untrack(editor);
        if (phase is null)
        {
            return;
        }

        EventHandler<int> handler = (_, line) => GoTo(editor, line);
        phase.GoToLineRequested += handler;
        editor.SetValue(TrackedProperty, phase);
        editor.SetValue(HandlerProperty, handler);
    }

    private static void Untrack(TextBox editor)
    {
        if (editor.GetValue(TrackedProperty) is { } phase && editor.GetValue(HandlerProperty) is { } handler)
        {
            phase.GoToLineRequested -= handler;
        }

        editor.SetValue(TrackedProperty, null);
        editor.SetValue(HandlerProperty, null);
    }

    // Posted, because a finding clicked while reading opens the editor first and it isn't shown yet.
    private static void GoTo(TextBox editor, int line) => Dispatcher.UIThread.Post(() =>
    {
        var (start, length) = LineSpan(editor.Text ?? string.Empty, line);
        editor.Focus();
        editor.CaretIndex = start;
        editor.SelectionStart = start;
        editor.SelectionEnd = start + length;
    }, DispatcherPriority.Background);
}

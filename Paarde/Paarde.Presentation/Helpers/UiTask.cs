using System.Diagnostics;

namespace Paarde.Presentation.Helpers;

// docs/adr/0006 rule 3: the one place a UI event starts async work it can't await. A lambda
// subscribed as `+= async (s, e) => ...` is an async void with no guard, so views write
// `+= (s, e) => UiTask.Run(..., "what")` instead. Callees handle the failures they expect (and
// show a status); this only stops an unexpected one from crashing the app.
public static class UiTask
{
    public static async void Run(Func<Task> work, string what)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
            // A newer request superseded this one (rule 4): not a failure.
        }
        // Boundary: the last stop before an async void rethrows on the UI thread and ends the
        // process, so anything the callee didn't handle is traced here instead.
        catch (Exception ex)
        {
            Trace.TraceError($"{what} failed: {ex}");
        }
    }
}

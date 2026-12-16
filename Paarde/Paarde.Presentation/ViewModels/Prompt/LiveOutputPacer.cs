using System.Diagnostics;
using System.Text;

namespace Paarde.Presentation.ViewModels.Prompt;

// Paces how often a run's live output reaches the page. Each push re-lays out the output box, and
// token-level streaming could otherwise push hundreds of times a second and starve clicks on the
// UI thread. The first chunk is pushed straight away; after that at most once per Refresh, with a
// timer (owned by PromptViewModel) pushing whatever is still waiting. UI thread only.
internal sealed class LiveOutputPacer
{
    public static readonly TimeSpan Refresh = TimeSpan.FromMilliseconds(100);

    // Only the end of a long transcript goes to the output box (it scrolls to the end anyway).
    public const int MaxShownChars = 12_000;

    private readonly StringBuilder _raw = new();
    private Stopwatch? _sinceLastPush;

    // True when text arrived that the page hasn't been given yet.
    public bool HasUnpushed { get; private set; }

    public void Reset()
    {
        _raw.Clear();
        _sinceLastPush = null;
        HasUnpushed = false;
    }

    // Adds a flushed chunk; true when the page should be updated now rather than by the timer.
    public bool Add(string chunk)
    {
        _raw.Append(chunk);
        HasUnpushed = true;
        return _sinceLastPush is null || _sinceLastPush.Elapsed >= Refresh;
    }

    // Marks a push and returns the raw output so far (null while none has arrived).
    public string? TakeForPush()
    {
        HasUnpushed = false;
        _sinceLastPush = Stopwatch.StartNew();
        return _raw.Length > 0 ? _raw.ToString() : null;
    }
}

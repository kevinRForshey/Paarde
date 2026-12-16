using System.Text;

namespace Paarde.Presentation.ViewModels.Prompt;

// A prompt run's live output, split out of PromptViewModel. Text deltas and tool calls arrive on
// the runner's background thread, often many per UI frame: Append buffers them and says when a UI
// flush needs posting, so a burst of tokens costs one UI update instead of one per token. The
// readable transcript ("Show output") is built here too, under the same lock, so a tool call
// lands between the text before and after it, and the UI thread only copies text out.
internal sealed class PromptOutputStream
{
    private readonly object _lock = new();
    private readonly StringBuilder _pending = new();
    private readonly LiveTranscript _transcript = new();
    private bool _flushPosted;

    // Raw characters received so far this run, and where the current attempt (the first try, or
    // the schema-retry) starts within them - both under _lock so a retry's boundary lines up
    // exactly with the deltas around it.
    private int _rawLength;
    private int _attemptStart;

    public void Reset()
    {
        lock (_lock)
        {
            _pending.Clear();
            _flushPosted = false;
            _rawLength = 0;
            _attemptStart = 0;
            _transcript.Reset();
        }
    }

    // Any thread. True when the caller should post a flush (none is pending yet).
    public bool Append(string text)
    {
        lock (_lock)
        {
            _pending.Append(text);
            _rawLength += text.Length;
            _transcript.Append(text);
            return RequestFlush();
        }
    }

    // Any thread: a finished tool call, as a line of its own in the transcript.
    public bool AppendActivity(string description)
    {
        lock (_lock)
        {
            _transcript.AppendActivity(description);
            return RequestFlush();
        }
    }

    // The schema-retry starts a fresh JSON object from here on.
    public void StartRetry(string note)
    {
        lock (_lock)
        {
            _attemptStart = _rawLength;
            _transcript.BeginRetry(note);
        }
    }

    // Everything buffered since the last flush, and which attempt it belongs to.
    public (string Chunk, int AttemptStart) TakePending()
    {
        lock (_lock)
        {
            var chunk = _pending.ToString();
            _pending.Clear();
            _flushPosted = false;
            return (chunk, _attemptStart);
        }
    }

    public void Discard()
    {
        lock (_lock)
        {
            _pending.Clear();
        }
    }

    // The end of the readable transcript, at most maxChars long.
    public string TranscriptTail(int maxChars)
    {
        lock (_lock)
        {
            return _transcript.Tail(maxChars);
        }
    }

    private bool RequestFlush()
    {
        if (_flushPosted)
        {
            return false;
        }

        _flushPosted = true;
        return true;
    }
}

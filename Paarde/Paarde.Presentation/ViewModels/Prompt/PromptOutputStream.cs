using System.Text;

using Paarde.Core.Helpers;

namespace Paarde.Presentation.ViewModels.Prompt;

// A prompt run's live output, split out of PromptViewModel. Text deltas arrive on a background
// thread, often many per UI frame: Append buffers them and says when a UI flush needs posting, so
// a burst of tokens costs one string rebuild and one TextBox relayout instead of one per token.
// ReadableText pulls the response's "tutorial" (or "answer") field out of the raw JSON as it
// grows, on the UI thread.
internal sealed class PromptOutputStream
{
    private static readonly string[] ReadableFieldKeys = ["tutorial", "answer"];

    private readonly object _lock = new();
    private readonly StringBuilder _pending = new();
    private bool _flushPosted;

    // Raw characters received so far this run, and where the current attempt (the first try, or
    // the schema-retry) starts within them - both under _lock so a retry's boundary lines up
    // exactly with the deltas around it.
    private int _rawLength;
    private int _attemptStart;

    // UI-thread state for the readable-field search.
    private int _extractAttemptStart;
    private int _extractScanFrom;
    private int _extractValueStart = -1;

    public void Reset()
    {
        lock (_lock)
        {
            _pending.Clear();
            _flushPosted = false;
            _rawLength = 0;
            _attemptStart = 0;
        }

        _extractAttemptStart = 0;
        _extractScanFrom = 0;
        _extractValueStart = -1;
    }

    // Any thread. True when the caller should post a flush (none is pending yet).
    public bool Append(string text)
    {
        lock (_lock)
        {
            _pending.Append(text);
            _rawLength += text.Length;
            if (_flushPosted)
            {
                return false;
            }

            _flushPosted = true;
            return true;
        }
    }

    // The schema-retry starts a fresh JSON object from here on.
    public void StartRetry()
    {
        lock (_lock)
        {
            _attemptStart = _rawLength;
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

    // The readable field decoded so far, or null while its key hasn't arrived. A retry restarts the
    // search at its own attempt; until the retry's field arrives the caller keeps showing the
    // first attempt's text rather than blanking.
    public string? ReadableText(string raw, int attemptStart)
    {
        if (attemptStart != _extractAttemptStart)
        {
            _extractAttemptStart = attemptStart;
            _extractScanFrom = attemptStart;
            _extractValueStart = -1;
        }

        if (_extractValueStart < 0)
        {
            _extractValueStart = StreamingJsonFieldReader.FindStringValueStart(raw, _extractScanFrom, ReadableFieldKeys);
            if (_extractValueStart < 0)
            {
                // Back off a little so a key split across two flushes is still found next time.
                _extractScanFrom = Math.Max(_extractAttemptStart, raw.Length - 64);
                return null;
            }
        }

        return StreamingJsonFieldReader.DecodePartialString(raw, _extractValueStart);
    }
}

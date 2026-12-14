using System.Globalization;
using System.Text;

namespace Paarde.Presentation.ViewModels.Prompt;

// What "Show output" shows while a run is going: everything the agent says, as it says it. The
// agent's text before its JSON answer (and between tool calls) is shown as is, each tool call gets
// a "› Read Foo.cs" line, and once the JSON answer starts only its readable parts are shown: the
// tutorial or answer, then each file's path and its content (or its edits' replacement text). The
// old panel showed only the decoded "tutorial" field, which for a spec draft is one sentence that
// arrives last, so the panel stayed empty until the run had finished.
//
// Fed one chunk at a time and never re-reads earlier text, so its cost stays proportional to what
// arrived, not to everything so far. Not thread-safe: PromptOutputStream calls it under its lock.
internal sealed class LiveTranscript
{
    // Keys whose string values a JSON answer starts with; a '{' followed by anything else is just
    // part of what the agent is saying.
    private static readonly string[] AnswerKeys = ["responseType", "tutorial", "answer", "files"];

    private const int MaxHeldChars = 32;

    private readonly StringBuilder _text = new();

    // Narration text from a '{' onward, held back until it's clear whether a JSON answer starts there.
    private readonly StringBuilder _held = new();

    // JSON answer state.
    private bool _inJson;
    private readonly Stack<bool> _containers = new(); // true = object, false = array
    private bool _expectKey;
    private bool _inString;
    private bool _stringIsKey;
    private bool _escape;
    private readonly StringBuilder _unicode = new();
    private readonly StringBuilder _key = new();
    private string _lastKey = string.Empty;
    private ValueKind _value;
    private readonly StringBuilder _path = new();

    private enum ValueKind
    {
        Hidden,
        Text,
        Path,
    }

    public void Reset()
    {
        _text.Clear();
        _held.Clear();
        ResetJson();
    }

    public void Append(string chunk)
    {
        foreach (var c in chunk)
        {
            Feed(c);
        }
    }

    public void AppendActivity(string description)
    {
        ReleaseHeld();
        EnsureLineStart();
        _text.Append("› ").Append(description).Append('\n');
    }

    // The schema retry answers again from scratch.
    public void BeginRetry(string note)
    {
        ReleaseHeld();
        ResetJson();
        EnsureBlankLine();
        _text.Append(note).Append("\n\n");
    }

    // The last maxChars characters (starting at a line break where there's one close by), so a
    // long document doesn't make every refresh re-lay out the whole thing.
    public string Tail(int maxChars)
    {
        var held = _inJson ? 0 : _held.Length;
        if (_text.Length + held <= maxChars)
        {
            return held == 0 ? _text.ToString() : _text.ToString() + _held;
        }

        var start = _text.Length - maxChars;
        for (var i = start - 1; i < Math.Min(_text.Length, start + 200); i++)
        {
            if (_text[i] == '\n')
            {
                start = i + 1;
                break;
            }
        }

        return "…\n" + _text.ToString(start, _text.Length - start) + (held == 0 ? string.Empty : _held.ToString());
    }

    public override string ToString() => Tail(int.MaxValue);

    private void Feed(char c)
    {
        if (_inJson)
        {
            FeedJson(c);
            return;
        }

        if (_held.Length > 0)
        {
            _held.Append(c);
            DecideHeld();
            return;
        }

        if (c == '{')
        {
            _held.Append(c);
            return;
        }

        _text.Append(c);
    }

    // Whether the held text, which starts with '{', is the start of the JSON answer.
    private void DecideHeld()
    {
        var i = 1;
        while (i < _held.Length && char.IsWhiteSpace(_held[i]))
        {
            i++;
        }

        if (i == _held.Length)
        {
            if (_held.Length > MaxHeldChars)
            {
                ReleaseHeld();
            }

            return;
        }

        if (_held[i] != '"')
        {
            ReleaseHeld();
            return;
        }

        var keyStart = i + 1;
        var keyEnd = keyStart;
        while (keyEnd < _held.Length && _held[keyEnd] != '"')
        {
            keyEnd++;
        }

        var key = _held.ToString(keyStart, keyEnd - keyStart);
        if (keyEnd == _held.Length)
        {
            // The key is still arriving: keep waiting while it could still be one of ours.
            if (!AnswerKeys.Any(k => k.StartsWith(key, StringComparison.Ordinal)))
            {
                ReleaseHeld();
            }

            return;
        }

        if (!AnswerKeys.Contains(key))
        {
            ReleaseHeld();
            return;
        }

        StartJson();
    }

    private void StartJson()
    {
        var held = _held.ToString();
        _held.Clear();
        _inJson = true;
        DropCodeFenceOpener();
        EnsureBlankLine();
        foreach (var c in held)
        {
            FeedJson(c);
        }
    }

    // The held '{' wasn't an answer: show it as ordinary text and carry on from the next character
    // (which may itself be a '{').
    private void ReleaseHeld()
    {
        if (_inJson || _held.Length == 0)
        {
            return;
        }

        var rest = _held.ToString(1, _held.Length - 1);
        _held.Clear();
        _text.Append('{');
        foreach (var c in rest)
        {
            Feed(c);
        }
    }

    private void FeedJson(char c)
    {
        if (_inString)
        {
            FeedString(c);
            return;
        }

        switch (c)
        {
            case '{':
                _containers.Push(true);
                _expectKey = true;
                break;
            case '[':
                _containers.Push(false);
                _expectKey = false;
                break;
            case '}':
            case ']':
                if (_containers.Count > 0)
                {
                    _containers.Pop();
                }

                _expectKey = false;
                if (_containers.Count == 0)
                {
                    // The answer is complete; anything after it is ordinary text again.
                    ResetJson();
                    EnsureBlankLine();
                }

                break;
            case ':':
                _expectKey = false;
                break;
            case ',':
                _expectKey = _containers.Count > 0 && _containers.Peek();
                break;
            case '"':
                StartString();
                break;
        }
    }

    private void StartString()
    {
        _inString = true;
        _escape = false;
        _unicode.Clear();
        _stringIsKey = _expectKey && _containers.Count > 0 && _containers.Peek();
        if (_stringIsKey)
        {
            _key.Clear();
            _value = ValueKind.Hidden;
            return;
        }

        switch (_lastKey)
        {
            case "tutorial":
            case "answer":
                _value = ValueKind.Text;
                break;
            case "content":
            case "replace":
                _value = ValueKind.Text;
                EnsureLineStart();
                break;
            case "path":
                _value = ValueKind.Path;
                _path.Clear();
                break;
            default:
                _value = ValueKind.Hidden;
                break;
        }
    }

    private void FeedString(char c)
    {
        if (_unicode.Length > 0)
        {
            _unicode.Append(c);
            if (_unicode.Length == 5)
            {
                if (int.TryParse(_unicode.ToString(1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    Emit((char)code);
                }

                _unicode.Clear();
            }

            return;
        }

        if (_escape)
        {
            _escape = false;
            switch (c)
            {
                case 'n': Emit('\n'); break;
                case 't': Emit('\t'); break;
                case 'r': break;
                case 'b':
                case 'f':
                    break;
                case 'u': _unicode.Append('u'); break;
                default: Emit(c); break; // \" \\ \/
            }

            return;
        }

        if (c == '\\')
        {
            _escape = true;
            return;
        }

        if (c == '"')
        {
            EndString();
            return;
        }

        Emit(c);
    }

    private void EndString()
    {
        _inString = false;
        if (_stringIsKey)
        {
            _lastKey = _key.ToString();
            return;
        }

        if (_value == ValueKind.Path)
        {
            EnsureBlankLine();
            _text.Append("── ").Append(_path).Append(" ──\n");
        }
        else if (_value == ValueKind.Text)
        {
            EnsureLineStart();
        }

        _value = ValueKind.Hidden;
    }

    private void Emit(char c)
    {
        if (_stringIsKey)
        {
            _key.Append(c);
            return;
        }

        switch (_value)
        {
            case ValueKind.Text:
                _text.Append(c);
                break;
            case ValueKind.Path:
                _path.Append(c);
                break;
        }
    }

    private void ResetJson()
    {
        _inJson = false;
        _containers.Clear();
        _expectKey = false;
        _inString = false;
        _stringIsKey = false;
        _escape = false;
        _unicode.Clear();
        _key.Clear();
        _lastKey = string.Empty;
        _value = ValueKind.Hidden;
        _path.Clear();
    }

    // A "```json" line just before the answer is noise once the answer is shown decoded.
    private void DropCodeFenceOpener()
    {
        var end = _text.Length;
        while (end > 0 && char.IsWhiteSpace(_text[end - 1]))
        {
            end--;
        }

        var lineStart = end;
        while (lineStart > 0 && _text[lineStart - 1] != '\n')
        {
            lineStart--;
        }

        var line = _text.ToString(lineStart, end - lineStart).Trim();
        if (line is "```" or "```json")
        {
            _text.Length = lineStart;
        }
    }

    private void EnsureLineStart()
    {
        if (_text.Length > 0 && _text[^1] != '\n')
        {
            _text.Append('\n');
        }
    }

    private void EnsureBlankLine()
    {
        if (_text.Length == 0)
        {
            return;
        }

        EnsureLineStart();
        if (_text.Length > 1 && _text[^2] != '\n')
        {
            _text.Append('\n');
        }
    }
}

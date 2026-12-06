using System.Globalization;
using System.Text;

namespace Paarde.Core.Helpers;

// Reads one string field (e.g. "tutorial") out of a JSON object that is still streaming in, so the
// UI can show the human-readable part of a response before the whole object has arrived. It is
// deliberately forgiving: no full JSON parse, just "find the first matching key, then decode its
// string value up to the closing quote or the end of what has arrived so far".
public static class StreamingJsonFieldReader
{
    // Index of the first character of the first matching key's string value (just past its opening
    // quote), searching text from startIndex, or -1 if no such key has arrived yet.
    public static int FindStringValueStart(string text, int startIndex, params string[] keys)
    {
        var i = Math.Max(0, startIndex);
        while ((i = text.IndexOf('"', i)) >= 0)
        {
            foreach (var key in keys)
            {
                var keyEnd = i + 1 + key.Length;
                if (keyEnd < text.Length && text[keyEnd] == '"' && string.CompareOrdinal(text, i + 1, key, 0, key.Length) == 0)
                {
                    var j = SkipWhitespace(text, keyEnd + 1);
                    if (j < text.Length && text[j] == ':')
                    {
                        j = SkipWhitespace(text, j + 1);
                        if (j < text.Length && text[j] == '"')
                        {
                            return j + 1;
                        }
                    }
                }
            }

            i++;
        }

        return -1;
    }

    // Decodes a JSON string value starting at valueStart, stopping at its closing quote or at the
    // end of text. An escape sequence cut off by the end of text is dropped until the rest arrives.
    public static string DecodePartialString(string text, int valueStart)
    {
        var sb = new StringBuilder();
        var i = valueStart;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '"')
            {
                break;
            }

            if (c != '\\')
            {
                sb.Append(c);
                i++;
                continue;
            }

            if (i + 1 >= text.Length)
            {
                break;
            }

            var e = text[i + 1];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u':
                    if (i + 6 > text.Length)
                    {
                        return sb.ToString();
                    }

                    if (int.TryParse(text.AsSpan(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                    {
                        sb.Append((char)code);
                    }

                    i += 6;
                    continue;
                default: sb.Append(e); break; // \" \\ \/ and anything unexpected
            }

            i += 2;
        }

        return sb.ToString();
    }

    private static int SkipWhitespace(string text, int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        return i;
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paarde.Core.Specs;

// specs/spec-closed-loop R2.1: one applied file for one task. Path is relative to the project root
// with '/' separators; ApplyId ties the entry to the apply that wrote it, so undoing that apply can
// remove it (R2.2).
public sealed record TraceEntry(string TaskId, string Path, int Added, int Removed, DateTimeOffset At, string ApplyId);

// specs/spec-closed-loop R2.2, NFR-4: specs/<name>/trace.json, committed with the spec. The output is
// deterministic so it diffs cleanly: entries sorted by task ID (T2 before T10), then path, then time;
// times in UTC; '\n' line endings on every platform. Reading never throws.
public static class TraceFile
{
    public const string FileName = "trace.json";
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        NewLine = "\n",
    };

    public static string PathIn(string folderPath) => System.IO.Path.Combine(folderPath, FileName);

    public static IReadOnlyList<TraceEntry> Read(string folderPath)
    {
        try
        {
            var path = PathIn(folderPath);
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // An empty list deletes the file, so a spec whose applies were all undone leaves nothing behind.
    public static void Write(string folderPath, IEnumerable<TraceEntry> entries)
    {
        var path = PathIn(folderPath);
        var sorted = Sort(entries);
        if (sorted.Count == 0)
        {
            File.Delete(path);
            return;
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(sorted));
        File.Move(temp, path, overwrite: true);
    }

    public static IReadOnlyList<TraceEntry> Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        try
        {
            var file = JsonSerializer.Deserialize<FileModel>(text, Options);
            return (file?.Entries ?? [])
                .Where(e => !string.IsNullOrWhiteSpace(e.TaskId) && !string.IsNullOrWhiteSpace(e.Path))
                .Select(e => new TraceEntry(e.TaskId!, NormalizePath(e.Path!), e.Added, e.Removed, e.At, e.ApplyId ?? string.Empty))
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<TraceEntry> entries)
    {
        var model = new FileModel
        {
            Version = CurrentVersion,
            Entries = Sort(entries).Select(e => new EntryModel
            {
                TaskId = e.TaskId,
                Path = NormalizePath(e.Path),
                Added = e.Added,
                Removed = e.Removed,
                At = e.At.ToUniversalTime(),
                ApplyId = e.ApplyId,
            }).ToList(),
        };
        return JsonSerializer.Serialize(model, Options) + "\n";
    }

    public static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }

    private static List<TraceEntry> Sort(IEnumerable<TraceEntry> entries) =>
        entries.Order(EntryOrder.Instance).ToList();

    private sealed class EntryOrder : IComparer<TraceEntry>
    {
        public static readonly EntryOrder Instance = new();

        public int Compare(TraceEntry? x, TraceEntry? y)
        {
            if (x is null || y is null)
            {
                return x is null ? (y is null ? 0 : -1) : 1;
            }

            var byTask = SpecIdOrder.Compare(x.TaskId, y.TaskId);
            if (byTask != 0)
            {
                return byTask;
            }

            var byPath = string.CompareOrdinal(NormalizePath(x.Path), NormalizePath(y.Path));
            if (byPath != 0)
            {
                return byPath;
            }

            var byTime = x.At.CompareTo(y.At);
            return byTime != 0 ? byTime : string.CompareOrdinal(x.ApplyId, y.ApplyId);
        }
    }

    private sealed class FileModel
    {
        public int Version { get; set; }

        public List<EntryModel>? Entries { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    private sealed class EntryModel
    {
        public string? TaskId { get; set; }

        public string? Path { get; set; }

        public int Added { get; set; }

        public int Removed { get; set; }

        public DateTimeOffset At { get; set; }

        public string? ApplyId { get; set; }
    }
}

// Orders spec IDs the way people read them: runs of digits compare as numbers, so T2 < T10 and
// R1.2 < R1.10. Ties fall back to ordinal order so the result is total.
public static class SpecIdOrder
{
    public static readonly IComparer<string> Comparer = Comparer<string>.Create(Compare);

    public static int Compare(string? x, string? y)
    {
        if (x is null || y is null)
        {
            return x is null ? (y is null ? 0 : -1) : 1;
        }

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var xEnd = i;
                while (xEnd < x.Length && char.IsAsciiDigit(x[xEnd]))
                {
                    xEnd++;
                }

                var yEnd = j;
                while (yEnd < y.Length && char.IsAsciiDigit(y[yEnd]))
                {
                    yEnd++;
                }

                var xDigits = x.AsSpan(i, xEnd - i).TrimStart('0');
                var yDigits = y.AsSpan(j, yEnd - j).TrimStart('0');
                var byNumber = xDigits.Length != yDigits.Length
                    ? xDigits.Length.CompareTo(yDigits.Length)
                    : xDigits.SequenceCompareTo(yDigits);
                if (byNumber != 0)
                {
                    return byNumber;
                }

                i = xEnd;
                j = yEnd;
                continue;
            }

            var byChar = x[i].CompareTo(y[j]);
            if (byChar != 0)
            {
                return byChar;
            }

            i++;
            j++;
        }

        var byLength = (x.Length - i).CompareTo(y.Length - j);
        return byLength != 0 ? byLength : string.CompareOrdinal(x, y);
    }
}

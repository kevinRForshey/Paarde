using System.Text.Json;

namespace Paarde.Core.Specs;

// Error is set when the run gave nothing usable (R4.5: the statuses then stay as they were). Dropped
// lists what validation removed, for the log.
public sealed record VerifyParseResult(IReadOnlyDictionary<string, AgentVerdict> Verdicts, IReadOnlyList<string> Dropped, string? Error)
{
    public bool Succeeded => Error is null;
}

// specs/spec-closed-loop R4.4, R4.5: reads the verify run's JSON, with or without prose or a code
// fence around it. Keeps only the IDs that were asked about and references inside the project.
public static class VerifyResponseParser
{
    public static VerifyParseResult Parse(string output, IReadOnlySet<string> askedIds)
    {
        var verdicts = new Dictionary<string, AgentVerdict>(StringComparer.OrdinalIgnoreCase);
        var dropped = new List<string>();
        var start = output.IndexOf('{');
        var end = output.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return Failed("The agent's answer had no JSON in it.");
        }

        try
        {
            using var document = JsonDocument.Parse(output[start..(end + 1)]);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return Failed("The agent's answer had no \"items\" list.");
            }

            foreach (var element in items.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var id = String(element, "id");
                var match = askedIds.FirstOrDefault(a => a.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                {
                    dropped.Add($"Unknown ID \"{id}\"");
                    continue;
                }

                if (StatusOf(String(element, "verdict")) is not { } status)
                {
                    dropped.Add($"{match}: unknown verdict \"{String(element, "verdict")}\"");
                    continue;
                }

                if (verdicts.ContainsKey(match))
                {
                    dropped.Add($"{match}: answered twice");
                    continue;
                }

                var references = new List<string>();
                if (element.TryGetProperty("references", out var refs) && refs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var r in refs.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String))
                    {
                        if (NormalizeReference(r.GetString()!) is { } reference)
                        {
                            references.Add(reference);
                        }
                        else
                        {
                            dropped.Add($"{match}: reference outside the project \"{r.GetString()}\"");
                        }
                    }
                }

                verdicts[match] = new AgentVerdict(match, status, String(element, "reason"), references.Distinct(StringComparer.Ordinal).ToList());
            }
        }
        catch (JsonException ex)
        {
            return Failed($"The agent's answer wasn't valid JSON: {ex.Message}");
        }

        return verdicts.Count == 0
            ? new VerifyParseResult(verdicts, dropped, "The agent's answer didn't judge any of the items.")
            : new VerifyParseResult(verdicts, dropped, null);

        VerifyParseResult Failed(string error) => new(new Dictionary<string, AgentVerdict>(), dropped, error);
    }

    // "src/A.cs:12" or "src/A.cs" → normalized with '/' separators; null for an absolute path or one
    // that climbs out of the project with "..".
    public static string? NormalizeReference(string reference)
    {
        var text = reference.Trim().Replace('\\', '/');
        var line = string.Empty;
        var colon = text.LastIndexOf(':');
        if (colon > 0 && int.TryParse(text[(colon + 1)..], out var number) && number > 0)
        {
            line = ":" + number;
            text = text[..colon];
        }

        if (text.StartsWith("./", StringComparison.Ordinal))
        {
            text = text[2..];
        }

        if (text.Length == 0 || text.StartsWith('/') || text.StartsWith('~') || (text.Length > 1 && text[1] == ':'))
        {
            return null;
        }

        var depth = 0;
        foreach (var segment in text.Split('/'))
        {
            depth += segment switch
            {
                ".." => -1,
                "." or "" => 0,
                _ => 1,
            };
            if (depth < 0)
            {
                return null;
            }
        }

        return text + line;
    }

    private static AgentStatus? StatusOf(string verdict) => verdict.ToLowerInvariant().Replace('-', '_').Replace(' ', '_') switch
    {
        "met" => AgentStatus.Met,
        "not_met" or "notmet" => AgentStatus.NotMet,
        "unsure" => AgentStatus.Unsure,
        _ => null,
    };

    private static string String(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty).Trim() : string.Empty;
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paarde.Core.Review;

// specs/enforced-code-review R1.1: how strictly Paarde enforces reviewing what the agent wrote.
// Ordered from least to most strict, so the stricter of two modes is the larger value (R8.2).
public enum ReviewMode
{
    Off,
    Required,
    SuperStrict,
}

// The rules one review runs under: the mode and when a change set counts as large (R1.2).
public sealed record ReviewPolicy(ReviewMode Mode, int LargeFileThreshold, int LargeLineThreshold, bool CommitTrailer = false)
{
    public const int DefaultLargeFileThreshold = 20;

    public const int DefaultLargeLineThreshold = 1000;

    public static ReviewPolicy Default { get; } = new(ReviewMode.Off, DefaultLargeFileThreshold, DefaultLargeLineThreshold);

    public bool IsEnforced => Mode != ReviewMode.Off;
}

// R8.1: the committed .paarde/review-policy.json. Every field is optional. Problem is set when the
// file couldn't be read as written (R8.6), in which case MinimumMode is Required (fail closed).
public sealed record RepoReviewPolicy(
    ReviewMode? MinimumMode = null,
    int? LargeFileThreshold = null,
    int? LargeLineThreshold = null,
    bool? CommitTrailer = null,
    string? Problem = null);

// R8: reads, writes and merges the repository review policy. Reading never throws.
public static class ReviewPolicyFile
{
    public const string RelativePath = ".paarde/review-policy.json";

    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string PathIn(string projectRoot) =>
        Path.Combine(projectRoot, ".paarde", "review-policy.json");

    // null when there's no project or no file: no policy.
    public static RepoReviewPolicy? Read(string? projectRoot)
    {
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return null;
        }

        string text;
        try
        {
            var path = PathIn(projectRoot);
            if (!File.Exists(path))
            {
                return null;
            }

            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FailClosed($"it couldn't be read ({ex.Message})");
        }

        return Parse(text);
    }

    public static RepoReviewPolicy Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return FailClosed("it isn't a JSON object");
            }

            var root = document.RootElement;
            ReviewMode? mode = null;
            if (TryGet(root, "minimumMode", out var modeElement) && modeElement.ValueKind != JsonValueKind.Null)
            {
                if (modeElement.ValueKind != JsonValueKind.String || ParseMode(modeElement.GetString()) is not { } parsed)
                {
                    return FailClosed($"minimumMode \"{modeElement}\" isn't off, required or superStrict");
                }

                mode = parsed;
            }

            return new RepoReviewPolicy(
                mode,
                ReadThreshold(root, "largeFileThreshold"),
                ReadThreshold(root, "largeLineThreshold"),
                TryGet(root, "commitTrailer", out var trailer) && trailer.ValueKind is JsonValueKind.True or JsonValueKind.False ? trailer.GetBoolean() : null);
        }
        catch (JsonException ex)
        {
            return FailClosed($"it isn't valid JSON ({ex.Message})");
        }
    }

    // R8.7: the only place Paarde writes the file. Temp file + rename, like spec.json.
    public static void Write(string projectRoot, ReviewPolicy policy)
    {
        var path = PathIn(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var body = new
        {
            version = CurrentVersion,
            minimumMode = ModeName(policy.Mode),
            largeFileThreshold = policy.LargeFileThreshold,
            largeLineThreshold = policy.LargeLineThreshold,
            commitTrailer = policy.CommitTrailer,
        };
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(body, WriteOptions) + "\n");
        File.Move(temp, path, overwrite: true);
    }

    // R8.2: the policy is a floor. The stricter mode wins, the lower threshold wins (fewer changes
    // count as large), and the repo can switch the commit trailer on but not off.
    public static ReviewPolicy Merge(ReviewPolicy local, RepoReviewPolicy? repo)
    {
        if (repo is null)
        {
            return local;
        }

        return new ReviewPolicy(
            repo.MinimumMode is { } min && min > local.Mode ? min : local.Mode,
            Math.Min(local.LargeFileThreshold, repo.LargeFileThreshold ?? int.MaxValue),
            Math.Min(local.LargeLineThreshold, repo.LargeLineThreshold ?? int.MaxValue),
            local.CommitTrailer || repo.CommitTrailer == true);
    }

    public static ReviewMode? ParseMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "off" => ReviewMode.Off,
        "required" => ReviewMode.Required,
        "superstrict" or "super-strict" or "super_strict" => ReviewMode.SuperStrict,
        _ => null,
    };

    public static string ModeName(ReviewMode mode) => mode switch
    {
        ReviewMode.Required => "required",
        ReviewMode.SuperStrict => "superStrict",
        _ => "off",
    };

    private static RepoReviewPolicy FailClosed(string reason) =>
        new(MinimumMode: ReviewMode.Required, Problem: $"{RelativePath} was ignored because {reason}. Required review is enforced until it's fixed.");

    private static int? ReadThreshold(JsonElement root, string name) =>
        TryGet(root, name, out var element) && element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value) && value >= 1
            ? value
            : null;

    private static bool TryGet(JsonElement root, string name, out JsonElement value)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paarde.Core.Specs;

// specs/sdd-workflow R2.2, R7.1: when each phase was approved and the content hash at that point.
public sealed record PhaseApproval(DateTimeOffset ApprovedAt, string Sha256);

// specs/sdd-workflow R7.1: the contents of specs/<name>/spec.json.
public sealed class SpecStatus
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    // Only Full and Quick are ever written; SingleDocument specs have no spec.json.
    public SpecKind Kind { get; set; } = SpecKind.Full;

    public Dictionary<string, PhaseApproval?> Phases { get; set; } = new();

    // specs/spec-closed-loop R3.1: each requirement's hash and text when requirements.md was last
    // approved, keyed by ID as written (R1.1, AC-2). Null in specs approved before this was recorded,
    // so their spec.json is unchanged (NFR-3).
    [JsonConverter(typeof(VerbatimKeysConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? RequirementHashes { get; set; }

    [JsonConverter(typeof(VerbatimKeysConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? RequirementTexts { get; set; }

    // NFR-3: fields this version doesn't know (written by a newer Paarde) are kept and written back.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    // False when no spec.json was read (missing, empty or unreadable). A spec with no spec.json
    // infers its kind from the files it has (SpecGate) and writes nothing until the user acts (R2.8).
    [JsonIgnore]
    public bool Exists { get; internal set; }

    public PhaseApproval? GetApproval(SpecPhase phase) =>
        Phases.TryGetValue(Key(phase), out var approval) ? approval : null;

    public void SetApproval(SpecPhase phase, PhaseApproval? approval) => Phases[Key(phase)] = approval;

    public static string Key(SpecPhase phase) => JsonNamingPolicy.CamelCase.ConvertName(phase.ToString());
}

// specs/sdd-workflow R7: reads and writes spec.json. Reading never throws (R7.3); writing goes
// through a temp file and a rename so a crash can't leave a half-written file (R7.4).
public static class SpecStatusFile
{
    public const string FileName = "spec.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string PathIn(string folderPath) => Path.Combine(folderPath, FileName);

    public static SpecStatus Read(string folderPath)
    {
        try
        {
            var path = PathIn(folderPath);
            if (!File.Exists(path))
            {
                return new SpecStatus();
            }

            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                return new SpecStatus();
            }

            var status = JsonSerializer.Deserialize<SpecStatus>(text, Options) ?? new SpecStatus();
            status.Phases = new Dictionary<string, PhaseApproval?>(
                status.Phases ?? [], StringComparer.OrdinalIgnoreCase);
            if (status.Kind == SpecKind.SingleDocument)
            {
                status.Kind = SpecKind.Full;
            }

            status.Exists = true;
            return status;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new SpecStatus();
        }
    }

    public static void Write(string folderPath, SpecStatus status)
    {
        status.Version = SpecStatus.CurrentVersion;
        var path = PathIn(folderPath);
        var temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(status) + "\n");
        File.Move(temp, path, overwrite: true);
        status.Exists = true;
    }

    internal static string Serialize(SpecStatus status) => JsonSerializer.Serialize(status, Options);
}

// spec.json's options name dictionary keys in camelCase, which would turn R1.1 into r1.1 and AC-2 into
// aC-2. Requirement maps keep their keys exactly as written, and read them case-insensitively.
internal sealed class VerbatimKeysConverter : JsonConverter<Dictionary<string, string>>
{
    public override Dictionary<string, string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected an object.");
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var key = reader.GetString()!;
            reader.Read();
            if (reader.TokenType == JsonTokenType.String)
            {
                result[key] = reader.GetString()!;
            }
            else
            {
                reader.Skip();
            }
        }

        return result;
    }

    public override void Write(Utf8JsonWriter writer, Dictionary<string, string> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (key, text) in value)
        {
            writer.WriteString(key, text);
        }

        writer.WriteEndObject();
    }
}

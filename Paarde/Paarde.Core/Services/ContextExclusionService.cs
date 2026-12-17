using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Paarde.Core.Contracts.Services;

namespace Paarde.Core.Services;

// specs/token-optimization R4. settings.local.json rather than settings.json: it's the per-user
// file Claude Code keeps out of git, so the rules never show up in the project's commits.
public class ContextExclusionService : IContextExclusionService
{
    // `./**/x/**` is a gitignore-style pattern relative to the working directory: x at any depth.
    // bin/ is only excluded for .NET, where it's always build output (in Ruby or Node it's scripts).
    private static readonly string[] AlwaysExcluded = ["node_modules"];

    private static readonly Dictionary<string, string[]> ExcludedByLanguage = new(StringComparer.Ordinal)
    {
        ["csharp"] = ["bin", "obj"],
        ["python"] = [".venv", "__pycache__"],
    };

    public IReadOnlyList<string> RulesFor(IEnumerable<string> languages) =>
        AlwaysExcluded
            .Concat(languages.SelectMany(language => ExcludedByLanguage.TryGetValue(language, out var folders) ? folders : []))
            .Distinct(StringComparer.Ordinal)
            .Select(folder => $"Read(./**/{folder}/**)")
            .ToList();

    public async Task<IReadOnlyList<string>> AddAsync(string projectPath, IReadOnlyList<string> rules)
    {
        var path = SettingsPath(projectPath);
        var root = await ReadAsync(path) ?? new JObject();
        var deny = DenyArray(root, create: true)!;
        var existing = deny.Select(token => token.Type == JTokenType.String ? token.Value<string>() : null).ToHashSet(StringComparer.Ordinal);

        var added = rules.Where(rule => !existing.Contains(rule)).Distinct(StringComparer.Ordinal).ToList();
        if (added.Count == 0)
        {
            return added;
        }

        foreach (var rule in added)
        {
            deny.Add(rule);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, root.ToString(Formatting.Indented) + Environment.NewLine);
        return added;
    }

    public async Task RemoveAsync(string projectPath, IReadOnlyList<string> rules)
    {
        var path = SettingsPath(projectPath);
        if (rules.Count == 0 || await ReadAsync(path) is not { } root || DenyArray(root, create: false) is not { } deny)
        {
            return;
        }

        var doomed = deny.Where(token => token.Type == JTokenType.String && rules.Contains(token.Value<string>()!, StringComparer.Ordinal)).ToList();
        if (doomed.Count == 0)
        {
            return;
        }

        foreach (var token in doomed)
        {
            token.Remove();
        }

        await File.WriteAllTextAsync(path, root.ToString(Formatting.Indented) + Environment.NewLine);
    }

    private static string SettingsPath(string projectPath) => Path.Combine(projectPath, ".claude", "settings.local.json");

    // A malformed file is left alone (null) rather than overwritten: it's the user's, and
    // replacing it would lose whatever they had in it. The caller reports the failure.
    private static async Task<JObject?> ReadAsync(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var text = await File.ReadAllTextAsync(path);
        return string.IsNullOrWhiteSpace(text)
            ? new JObject()
            : JObject.Parse(text);
    }

    private static JArray? DenyArray(JObject root, bool create)
    {
        if (root["permissions"] is not JObject permissions)
        {
            if (!create)
            {
                return null;
            }

            permissions = new JObject();
            root["permissions"] = permissions;
        }

        if (permissions["deny"] is JArray deny)
        {
            return deny;
        }

        if (!create)
        {
            return null;
        }

        deny = new JArray();
        permissions["deny"] = deny;
        return deny;
    }
}

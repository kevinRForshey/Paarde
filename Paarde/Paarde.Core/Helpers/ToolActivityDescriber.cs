using Newtonsoft.Json.Linq;

namespace Paarde.Core.Helpers;

// Turns one read-only tool call into a short, human-readable description for
// ILlmRunner's onToolActivity callback. Shared between ClaudeCliRunner (whose tool names/fields
// come straight from the CLI's own built-in Read/Grep/Glob tools) and AnthropicApiRunner (whose
// read_file/grep/glob tool schemas are this app's own, with different names and field names) so
// both runners describe the same three operations the same way regardless of which is active.
public static class ToolActivityDescriber
{
    public static string Describe(string toolName, JObject? input)
    {
        var path = input?["file_path"]?.ToString() ?? input?["path"]?.ToString();
        var pattern = input?["pattern"]?.ToString();
        var command = input?["command"]?.ToString();

        // specs/ease-of-use R6.1: the CLI reports every tool call, not just the read-only ones, so
        // edits, writes and commands get their own wording for the one-line activity.
        return toolName.ToLowerInvariant() switch
        {
            "read" or "read_file" => $"Reading `{path}`",
            "edit" or "multiedit" => $"Editing `{path}`",
            "write" or "write_file" => $"Writing `{path}`",
            "bash" => $"Running `{command}`",
            "grep" => $"Searching for `{pattern}`",
            "glob" => $"Listing `{pattern}`",
            _ => $"Using tool `{toolName}`",
        };
    }
}

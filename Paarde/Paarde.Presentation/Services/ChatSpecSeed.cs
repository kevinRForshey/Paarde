using System.Text;

using Paarde.Core.Specs;

namespace Paarde.Presentation.Services;

// specs/code-mode T17 (R8.2), design §7. Pure: the describe card's name and description for "Turn
// chat into a spec", from the Code session's prompts and the files its applies changed.
public static class ChatSpecSeed
{
    public static (string Name, string Description) Build(IReadOnlyList<string> prompts, IReadOnlyList<string> changedFiles)
    {
        var asked = prompts.Select(OneLine).Where(p => p.Length > 0).ToList();
        var builder = new StringBuilder();
        if (asked.Count > 0)
        {
            builder.Append("What was asked:\n");
            foreach (var prompt in asked)
            {
                builder.Append("- ").Append(prompt).Append('\n');
            }
        }

        if (changedFiles.Count > 0)
        {
            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append("Files involved:\n");
            foreach (var file in changedFiles)
            {
                builder.Append("- `").Append(file).Append("`\n");
            }
        }

        // R8.2.3: the same slugging + New spec uses for its folder name.
        var name = asked.Count > 0 ? SpecScaffold.Slug(asked[0]) : string.Empty;
        return (name, builder.ToString().TrimEnd());
    }

    private static string OneLine(string text) => text.ReplaceLineEndings(" ").Trim();
}

using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Presentation.ViewModels.Prompt;

// The candidates for the prompt box's `@`-mention popup. The tree is built lazily with the same
// FileTreeBuilder walk Explorer uses (so gitignored and `.git` entries never show up) and cached
// across keystrokes: re-walking it on every keystroke would make typing lag on a large repo. It is
// rebuilt when the working directory differs from the cached one, or after Invalidate.
internal sealed class MentionFileIndex
{
    private FileTreeEntry? _tree;
    private string? _treeDirectory;

    // A blank working directory (nothing to search) or a missing one (a stale or mistyped path)
    // gives no matches rather than throwing, which closes the popup.
    public IReadOnlyList<string> FindMatches(string workingDirectory, string query)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
        {
            return [];
        }

        if (_tree is null || _treeDirectory != workingDirectory)
        {
            _tree = FileTreeBuilder.Build(workingDirectory);
            _treeDirectory = workingDirectory;
        }

        return FileMentionMatcher.FindMatches(_tree, query);
    }

    public void Invalidate() => _tree = null;
}

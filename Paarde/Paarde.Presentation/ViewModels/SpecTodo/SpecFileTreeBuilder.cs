using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels.SpecTodo;

// The spec-file pane: the discovered spec files as a folder tree under the spec folder, plus an
// "Other files" folder for files browsed from elsewhere. Folders sort before files, each
// alphabetically, at every level.
internal static class SpecFileTreeBuilder
{
    // Path of the "Other files" folder node; the NUL keeps it from colliding with a real folder.
    public const string OtherFilesPath = "\u0000other";

    // filter matches anywhere in a file's display path; while filtering every folder is expanded,
    // otherwise folders in collapsedFolders stay collapsed. Shown counts the files that passed.
    public static (IReadOnlyList<SpecFileNodeViewModel> Nodes, int Shown) Build(
        IEnumerable<SpecFileOption> specs,
        string? specFolder,
        string filter,
        IReadOnlySet<string> collapsedFolders,
        Action<SpecFileNodeViewModel, bool> folderExpandedChanged)
    {
        filter = filter.Trim();
        var filtering = filter.Length > 0;
        var folders = new Dictionary<string, SpecFileNodeViewModel>(StringComparer.Ordinal);
        var roots = new List<SpecFileNodeViewModel>();
        SpecFileNodeViewModel? other = null;
        var shown = 0;

        foreach (var option in specs)
        {
            if (filtering && !option.DisplayPath.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            shown++;
            if (string.IsNullOrWhiteSpace(specFolder) || !SpecPaths.IsUnder(option.FullPath, specFolder))
            {
                other ??= SpecFileNodeViewModel.ForFolder("SpecTodo_OtherFiles".Resolve(), OtherFilesPath, null, folderExpandedChanged);
                other.Children.Add(SpecFileNodeViewModel.ForFile(option, option.FullPath, other));
                continue;
            }

            var parts = option.DisplayPath.Split('/');
            SpecFileNodeViewModel? parent = null;
            for (var p = 0; p < parts.Length - 1; p++)
            {
                var path = string.Join('/', parts, 0, p + 1);
                if (!folders.TryGetValue(path, out var node))
                {
                    node = SpecFileNodeViewModel.ForFolder(parts[p], path, parent, folderExpandedChanged);
                    folders[path] = node;
                    (parent?.Children ?? (IList<SpecFileNodeViewModel>)roots).Add(node);
                }

                parent = node;
            }

            (parent?.Children ?? (IList<SpecFileNodeViewModel>)roots).Add(SpecFileNodeViewModel.ForFile(option, parts[^1], parent));
        }

        var nodes = Sort(roots).ToList();
        if (other is not null)
        {
            nodes.Add(other);
        }

        foreach (var node in nodes.SelectMany(n => n.SelfAndDescendants()).Where(n => n.IsFolder))
        {
            node.SetExpandedSilently(filtering || !collapsedFolders.Contains(node.Path));
        }

        return (nodes, shown);
    }

    private static List<SpecFileNodeViewModel> Sort(IEnumerable<SpecFileNodeViewModel> nodes)
    {
        var sorted = nodes
            .OrderBy(n => n.IsFile)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var node in sorted.Where(n => n.IsFolder))
        {
            var children = Sort(node.Children);
            node.Children.Clear();
            foreach (var child in children)
            {
                node.Children.Add(child);
            }
        }

        return sorted;
    }
}

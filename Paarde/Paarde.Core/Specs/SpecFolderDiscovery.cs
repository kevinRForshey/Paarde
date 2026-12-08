namespace Paarde.Core.Specs;

// specs/sdd-workflow R1.1, R1.2, R1.4: groups SpecFileDiscovery.Discover's file list (NFR-3: no
// second walk of the disk) into specs. A direct child folder of specs/ or .kiro/specs/ holding at
// least one phase document is one spec; its other Markdown files are ignored by the phase model.
// Every other discovered file is a single-document task list.
public static class SpecFolderDiscovery
{
    private static readonly string[][] SpecRoots = [["specs"], [".kiro", "specs"]];

    public static IReadOnlyList<SpecFolder> Group(string root, IReadOnlyList<string> discovered)
    {
        var folders = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var folderOrder = new List<string>();
        var loose = new List<string>();

        foreach (var file in discovered)
        {
            var folder = SpecFolderOf(root, file);
            if (folder is null)
            {
                loose.Add(file);
                continue;
            }

            if (!folders.TryGetValue(folder, out var files))
            {
                files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                folders[folder] = files;
                folderOrder.Add(folder);
            }

            files.TryAdd(Path.GetFileName(file), file);
        }

        var specs = new List<SpecFolder>();
        foreach (var folder in folderOrder)
        {
            var files = folders[folder];
            files.TryGetValue(SpecFolder.RequirementsFileName, out var requirements);
            files.TryGetValue(SpecFolder.DesignFileName, out var design);
            files.TryGetValue(SpecFolder.TasksFileName, out var tasks);

            if (requirements is null && design is null && tasks is null)
            {
                // No phase documents: the folder's files are plain task lists (R1.2).
                loose.AddRange(files.Values);
                continue;
            }

            specs.Add(SpecFolder.ForFolder(folder, requirements, design, tasks));
        }

        var looseSet = new HashSet<string>(loose, StringComparer.Ordinal);
        return specs
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.FolderPath, StringComparer.OrdinalIgnoreCase)
            .Concat(discovered
                .Where(looseSet.Contains)
                .Select(f => SpecFolder.ForDocument(Relative(root, f), f)))
            .ToList();
    }

    // The spec folder (specs/<name> or .kiro/specs/<name>) a file sits directly in, or null.
    private static string? SpecFolderOf(string root, string file)
    {
        var parts = Relative(root, file).Split('/');
        foreach (var specRoot in SpecRoots)
        {
            if (parts.Length != specRoot.Length + 2)
            {
                continue;
            }

            var matches = true;
            for (var i = 0; i < specRoot.Length; i++)
            {
                matches &= string.Equals(parts[i], specRoot[i], StringComparison.OrdinalIgnoreCase);
            }

            if (matches)
            {
                return Path.GetDirectoryName(file);
            }
        }

        return null;
    }

    private static string Relative(string root, string fullPath) =>
        Path.GetRelativePath(root, fullPath).Replace(Path.DirectorySeparatorChar, '/');
}

using Paarde.Core.Helpers;
using Paarde.Core.Specs;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T1, T2.
public class SpecFolderDiscoveryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;

    public void Dispose() => TempDirectory.Delete(_dir);

    private string Write(string relative, string text = "# x\n")
    {
        var path = Path.Combine(_dir, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private IReadOnlyList<SpecFolder> Group() => SpecFolderDiscovery.Group(_dir, SpecFileDiscovery.Discover(_dir));

    [Fact]
    public void AFolderWithPhaseDocumentsIsOneSpec()
    {
        var req = Write("specs/todo-cli/requirements.md");
        var tasks = Write("specs/todo-cli/tasks.md");
        Write("specs/todo-cli/notes.md");

        var spec = Assert.Single(Group());

        Assert.Equal("todo-cli", spec.Name);
        Assert.False(spec.IsSingleDocument);
        Assert.Equal(Path.Combine(_dir, "specs", "todo-cli"), spec.FolderPath);
        Assert.Equal(req, spec.RequirementsPath);
        Assert.Equal(Path.Combine(_dir, "specs", "todo-cli", "design.md"), spec.DesignPath);
        Assert.Equal(tasks, spec.TasksPath);
    }

    [Fact]
    public void PhaseFileNamesMatchCaseInsensitively()
    {
        var req = Write("specs/a/Requirements.md");
        var tasks = Write("specs/a/TASKS.md");

        var spec = Assert.Single(Group());

        Assert.Equal(req, spec.RequirementsPath);
        Assert.Equal(tasks, spec.TasksPath);
    }

    [Fact]
    public void KiroSpecsAreFolders()
    {
        Write(".kiro/specs/login/design.md");

        var spec = Assert.Single(Group());

        Assert.Equal("login", spec.Name);
        Assert.Equal(Path.Combine(_dir, ".kiro", "specs", "login"), spec.FolderPath);
    }

    [Fact]
    public void LooseAndDeepFilesAreSingleDocumentsAfterFolders()
    {
        Write("ROADMAP.md");
        Write("specs/notes.md");
        Write("specs/old/plan.md");
        Write("specs/b/tasks.md");
        Write("specs/a/deep/tasks.md");
        Write("specs/a/design.md");

        var specs = Group();

        Assert.Equal(["a", "b"], specs.Where(s => !s.IsSingleDocument).Select(s => s.Name));
        var singles = specs.Where(s => s.IsSingleDocument).Select(s => s.Name).ToList();
        Assert.Equal(4, singles.Count);
        Assert.Contains("ROADMAP.md", singles);
        Assert.Contains("specs/notes.md", singles);
        Assert.Contains("specs/old/plan.md", singles);
        Assert.Contains("specs/a/deep/tasks.md", singles);
        Assert.Equal("ROADMAP.md", singles[^1]);
        Assert.All(specs.Take(2), s => Assert.False(s.IsSingleDocument));
    }

    [Fact]
    public void SingleDocumentHasOnlyATasksPhase()
    {
        var path = Write("TODO.md");

        var spec = Assert.Single(Group());

        Assert.True(spec.IsSingleDocument);
        Assert.Equal(path, spec.PathFor(SpecPhase.Tasks));
        Assert.Null(spec.PathFor(SpecPhase.Requirements));
        Assert.Null(spec.PathFor(SpecPhase.Design));
    }

    [Fact]
    public void ForFolderDefaultsMissingPhasePaths()
    {
        var spec = SpecFolder.ForFolder(Path.Combine(_dir, "specs", "x") + Path.DirectorySeparatorChar);

        Assert.Equal("x", spec.Name);
        Assert.EndsWith("requirements.md", spec.PathFor(SpecPhase.Requirements));
        Assert.EndsWith("design.md", spec.PathFor(SpecPhase.Design));
        Assert.EndsWith("tasks.md", spec.PathFor(SpecPhase.Tasks));
        Assert.Equal("design.md", SpecFolder.FileNameFor(SpecPhase.Design));
    }

    [Fact]
    public void EmptyInputGivesNoSpecs() => Assert.Empty(SpecFolderDiscovery.Group(_dir, []));
}

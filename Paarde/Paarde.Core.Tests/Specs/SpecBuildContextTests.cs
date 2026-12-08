using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T20 (R6.1, R2.7): the open tasks, gate and context the Build step uses.
public class SpecBuildContextTests : IDisposable
{
    private const string Requirements = "# R\n### R1 — List\n- **R1.1** Show items.\n- **R1.2** Add items.\n";
    private const string Design = "# D\nA list view.\n";
    private const string Tasks = "# Tasks\n- [x] **T1** Show the list _(R1.1)_\n- [ ] **T2**: Add an item _(R1.2)_\n- [ ] Polish the styles\n";

    private readonly string _root = Directory.CreateTempSubdirectory("PaardeBuildContext_").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(bool requirements = true, bool design = true, bool approve = true)
    {
        var folder = Path.Combine(_root, "specs", "todo");
        Directory.CreateDirectory(folder);
        var texts = new Dictionary<SpecPhase, string?>
        {
            [SpecPhase.Requirements] = requirements ? Requirements : null,
            [SpecPhase.Design] = design ? Design : null,
            [SpecPhase.Tasks] = Tasks,
        };
        var status = new SpecStatus { Kind = SpecKind.Full };
        foreach (var (phase, text) in texts)
        {
            if (text is null)
            {
                continue;
            }

            File.WriteAllText(Path.Combine(folder, SpecFolder.FileNameFor(phase)), text);
            if (approve)
            {
                status.SetApproval(phase, new PhaseApproval(DateTimeOffset.UnixEpoch, SpecContentHash.ComputeFor(phase, text)));
            }
        }

        SpecStatusFile.Write(folder, status);
        return Path.Combine(folder, SpecFolder.TasksFileName);
    }

    [Fact]
    public void Load_AnApprovedFolderSpec_ListsOpenTasksWithIdsAndCoverage()
    {
        var context = SpecBuildContext.Load(Folder());

        Assert.True(context.CanBuild);
        Assert.Equal(SpecKind.Full, context.Gate.Kind);
        Assert.Equal(Requirements, context.RequirementsText);
        Assert.Equal(Design, context.DesignText);
        Assert.Collection(
            context.OpenTasks,
            t =>
            {
                Assert.Equal("T2", t.Id);
                Assert.Equal("Add an item", t.Title);
                Assert.Equal(["R1.2"], t.Covers);
                Assert.Equal("R1.2", t.CoversText);
                Assert.True(t.HasCovers);
                Assert.NotNull(t.Item);
            },
            t =>
            {
                Assert.Equal("#3", t.Id);
                Assert.Equal("Polish the styles", t.Title);
                Assert.False(t.HasCovers);
            });
    }

    [Fact]
    public void Load_AnUnapprovedSpec_CantBeBuilt()
    {
        var context = SpecBuildContext.Load(Folder(approve: false));

        Assert.False(context.CanBuild);
        Assert.False(string.IsNullOrEmpty(context.Gate.BuildBlockedReason));
    }

    [Fact]
    public void Load_PrefersTheDocumentInMemory()
    {
        var path = Folder();
        var edited = SpecParser.Parse("# Tasks\n- [ ] **T7** Something new\n");

        var context = SpecBuildContext.Load(path, edited);

        Assert.Equal("T7", Assert.Single(context.OpenTasks).Id);
    }

    [Fact]
    public void Load_ASingleDocument_HasNoRequirementsOrDesign()
    {
        var path = Path.Combine(_root, "ROADMAP.md");
        File.WriteAllText(path, "# Roadmap\n- [ ] Ship it\n");

        var context = SpecBuildContext.Load(path);

        Assert.True(context.Spec.IsSingleDocument);
        Assert.Equal("ROADMAP", context.Spec.Name);
        Assert.Null(context.RequirementsText);
        Assert.Null(context.DesignText);
        Assert.Equal("Ship it", Assert.Single(context.OpenTasks).Title);
    }

    [Fact]
    public void Load_AMissingFile_HasNoTasks()
    {
        var context = SpecBuildContext.Load(Path.Combine(_root, "nope", "tasks.md"));

        Assert.Empty(context.OpenTasks);
        Assert.False(context.CanBuild);
    }

    [Theory]
    [InlineData("**T3** Parse the CSV _(R1.1)_", true, "Parse the CSV")]
    [InlineData("T3: Parse the CSV (R1.1, R1.2)", true, "Parse the CSV")]
    [InlineData("3.2 — Parse the CSV", true, "Parse the CSV")]
    [InlineData("Parse the CSV _(R1.1)_", false, "Parse the CSV _(R1.1)_")]
    [InlineData("T3", true, "T3")]
    [InlineData("Plain title", true, "Plain title")]
    public void DisplayTitle_StripsTheIdAndReferenceGroup(string title, bool stripReferences, string expected) =>
        Assert.Equal(expected, SpecBuildContext.DisplayTitle(title, stripReferences));
}

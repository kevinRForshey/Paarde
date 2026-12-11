using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/quick-run T1 (R2.3, R3.3): the plan is saved as an approved quick spec, and tasks are ticked by ID.
public sealed class QuickSpecTests : IDisposable
{
    private const string Plan = "# Tasks\n\n- [ ] T1 Add the parser\n- [ ] T2 Wire up the flag\n  - [ ] Read it from args\n";

    private readonly string _temp = Directory.CreateTempSubdirectory("paarde-quickspec").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private string TasksPath => Path.Combine(_temp, "specs", "verbose", "tasks.md");

    [Fact]
    public void Save_WritesTasksAndAnApprovedQuickStatus()
    {
        var spec = QuickSpec.Save(TasksPath, Plan);

        Assert.Equal(Plan, File.ReadAllText(TasksPath));
        var status = SpecStatusFile.Read(Path.GetDirectoryName(TasksPath)!);
        Assert.Equal(SpecKind.Quick, status.Kind);
        Assert.Equal(SpecContentHash.ComputeFor(SpecPhase.Tasks, Plan), status.GetApproval(SpecPhase.Tasks)!.Sha256);
        Assert.Equal(TasksPath, spec.PathFor(SpecPhase.Tasks));
    }

    // Leaf items are the tasks (TaskIdAssigner): T2 has a sub-item, so the sub-item is built.
    [Fact]
    public void OpenTasks_ListsTheLeafTasksWithTheirIds()
    {
        QuickSpec.Save(TasksPath, Plan);

        Assert.Equal(["T1", "#2"], QuickSpec.OpenTasks(TasksPath).Select(t => t.Id));
    }

    [Fact]
    public void MarkDone_TicksTheTaskAndSavesIt()
    {
        QuickSpec.Save(TasksPath, Plan);

        Assert.True(QuickSpec.MarkDone(TasksPath, "#2"));

        Assert.Equal(["T1"], QuickSpec.OpenTasks(TasksPath).Select(t => t.Id));
        Assert.Contains("- [x] Read it from args", File.ReadAllText(TasksPath));
    }

    [Fact]
    public void MarkDone_UnknownOrDoneTask_ReturnsFalse()
    {
        QuickSpec.Save(TasksPath, Plan);
        QuickSpec.MarkDone(TasksPath, "T1");

        Assert.False(QuickSpec.MarkDone(TasksPath, "T1"));
        Assert.False(QuickSpec.MarkDone(TasksPath, "T9"));
    }
}

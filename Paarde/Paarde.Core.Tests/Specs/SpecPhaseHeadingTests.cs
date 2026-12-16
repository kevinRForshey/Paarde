using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/clean-flow-ui T10 (R3.4).
public class SpecPhaseHeadingTests
{
    [Theory]
    [InlineData(SpecPhase.Requirements, "todo", "Requirements")]
    [InlineData(SpecPhase.Requirements, "todo", "  requirements ")]
    [InlineData(SpecPhase.Design, "todo", "Design — todo")]
    [InlineData(SpecPhase.Design, "todo", "DESIGN - Todo")]
    [InlineData(SpecPhase.Tasks, "todo", "Tasks: todo")]
    [InlineData(SpecPhase.Tasks, "build-and-run", "Tasks – Build and run")]
    [InlineData(SpecPhase.Requirements, "spec_todo", "Requirements — Spec todo")]
    public void PhaseNameAlone_OrWithTheSpecName_IsRedundant(SpecPhase phase, string spec, string heading) =>
        Assert.True(SpecPhaseHeading.IsRedundant(phase, spec, heading));

    [Theory]
    [InlineData(SpecPhase.Requirements, "export", "Requirements for export v2 migration plan")]
    [InlineData(SpecPhase.Requirements, "command-palette", "Requirements — Command palette & Quick Open")]
    [InlineData(SpecPhase.Design, "todo", "Requirements")]
    [InlineData(SpecPhase.Tasks, "todo", "Implementation tasks — todo")]
    [InlineData(SpecPhase.Tasks, "todo", "Tasksmaster")]
    [InlineData(SpecPhase.Design, "todo", "Design — todo app")]
    public void AHeadingThatSaysMore_IsKept(SpecPhase phase, string spec, string heading) =>
        Assert.False(SpecPhaseHeading.IsRedundant(phase, spec, heading));
}

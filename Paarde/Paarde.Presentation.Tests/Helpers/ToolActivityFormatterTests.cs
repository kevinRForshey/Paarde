using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Tests.Helpers;

public class ToolActivityFormatterTests
{
    [Fact]
    public void Short_MakesPathsRelativeAndDropsBackticks()
    {
        Assert.Equal("Reading src/Todo.cs", ToolActivityFormatter.Short("Reading `/work/app/src/Todo.cs`", "/work/app"));
        Assert.Equal("Reading /elsewhere/x.cs", ToolActivityFormatter.Short("Reading `/elsewhere/x.cs`", "/work/app/"));
    }

    [Fact]
    public void Short_TruncatesLongTargets()
    {
        var text = ToolActivityFormatter.Short("Running `" + new string('x', 200) + "`", null);

        Assert.Equal("Running ".Length + ToolActivityFormatter.MaxTargetLength, text.Length);
        Assert.EndsWith("…", text);
    }

    [Fact]
    public void Short_KeepsADescriptionWithoutATarget()
    {
        Assert.Equal("Thinking", ToolActivityFormatter.Short("Thinking", "/w"));
    }

    [Fact]
    public void Latest_CollapsesTrailingEditsOfDifferentFiles()
    {
        string[] log = ["Reading `/w/a.cs`", "Editing `/w/a.cs`", "Editing `/w/b.cs`", "Editing `/w/a.cs`"];

        Assert.Equal("Editing 2 files", ToolActivityFormatter.Latest(log, "/w"));
    }

    [Fact]
    public void Latest_ShowsTheOneFileWhenTheRunIsTheSameFile()
    {
        string[] log = ["Editing `/w/a.cs`", "Editing `/w/a.cs`"];

        Assert.Equal("Editing a.cs", ToolActivityFormatter.Latest(log, "/w"));
    }

    [Fact]
    public void Latest_DoesNotCollapseCommands()
    {
        string[] log = ["Running `dotnet build`", "Running `dotnet test`"];

        Assert.Equal("Running dotnet test", ToolActivityFormatter.Latest(log, "/w"));
    }

    [Fact]
    public void Latest_EmptyLogIsEmpty()
    {
        Assert.Equal(string.Empty, ToolActivityFormatter.Latest([], "/w"));
    }
}

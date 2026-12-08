using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.SpecTodo;

namespace Paarde.Presentation.Tests.ViewModels.SpecTodo;

// The pieces split out of SpecTodoViewModel, tested on their own.
public class SpecPathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "paarde-paths");

    [Fact]
    public void Same_IgnoresTrailingSeparatorAndDotSegments()
    {
        Assert.True(SpecPaths.Same(Root, Root + Path.DirectorySeparatorChar));
        Assert.True(SpecPaths.Same(Path.Combine(Root, "a", "..", "b"), Path.Combine(Root, "b")));
        Assert.False(SpecPaths.Same(Path.Combine(Root, "a"), Path.Combine(Root, "b")));
    }

    [Fact]
    public void Same_TwoBlanksMatch_BlankAndPathDoNot()
    {
        Assert.True(SpecPaths.Same(null, " "));
        Assert.False(SpecPaths.Same(null, Root));
        Assert.False(SpecPaths.Same(Root, string.Empty));
    }

    [Fact]
    public void IsUnder_FolderItselfAndDescendantsOnly()
    {
        Assert.True(SpecPaths.IsUnder(Root, Root));
        Assert.True(SpecPaths.IsUnder(Path.Combine(Root, "specs", "a.md"), Root));
        Assert.False(SpecPaths.IsUnder(Path.Combine(Path.GetTempPath(), "other.md"), Root));
        Assert.False(SpecPaths.IsUnder(Path.Combine(Root, "a.md"), " "));
    }

    [Fact]
    public void Display_RelativeWithSlashesInside_FullPathOutside()
    {
        Assert.Equal("specs/a.md", SpecPaths.Display(Path.Combine(Root, "specs", "a.md"), Root));
        var outside = Path.Combine(Path.GetTempPath(), "other.md");
        Assert.Equal(outside, SpecPaths.Display(outside, Root));
        Assert.Equal(outside, SpecPaths.Display(outside, null));
    }
}

public class SpecTodoRowBuilderTests
{
    private const string Spec =
        "# Plan\n" +
        "\n" +
        "## Epic: Engine\n" +
        "\n" +
        "- [x] Task: Parse\n" +
        "- [ ] Write\n" +
        "  - [x] Sub one\n" +
        "  - [ ] Sub two\n";

    private static readonly SpecTodoRowBuilder Builder = new(_ => { }, (_, _) => { });

    private static SpecTodoRowQuery Query(SpecTodoViewMode mode = SpecTodoViewMode.Hierarchy, SpecTodoFilter filter = SpecTodoFilter.All, string search = "") =>
        new(mode, filter, search);

    private static List<SpecTodoItemViewModel> Flatten(IEnumerable<SpecTodoItemViewModel> rows) =>
        rows.SelectMany(r => r.SelfAndDescendants()).ToList();

    [Fact]
    public void Hierarchy_KeepsTreeAndExpandsRowsWithChildren()
    {
        var rows = Builder.Build(SpecParser.Parse(Spec), Query(), new HashSet<string>());

        var plan = Assert.Single(rows);
        var epic = Assert.Single(plan.Children);
        Assert.True(plan.IsExpanded && epic.IsExpanded);
        Assert.Equal(["Parse", "Write"], epic.Children.Select(c => c.Title));
        Assert.All(Flatten(rows), r => Assert.True(r.CanLocate));
    }

    [Fact]
    public void Hierarchy_RemembersCollapsedRows_UnlessSearching()
    {
        var document = SpecParser.Parse(Spec);
        var key = Builder.Build(document, Query(), new HashSet<string>())[0].Key;
        var collapsed = new HashSet<string> { key };

        Assert.False(Builder.Build(document, Query(), collapsed)[0].IsExpanded);
        Assert.True(Builder.Build(document, Query(search: "sub"), collapsed)[0].IsExpanded);
    }

    [Fact]
    public void Hierarchy_OpenFilter_KeepsAncestorsOfOpenItems()
    {
        var rows = Builder.Build(SpecParser.Parse(Spec), Query(filter: SpecTodoFilter.Open), new HashSet<string>());

        var titles = Flatten(rows).Select(r => r.Title).ToList();
        Assert.Contains("Sub two", titles);
        Assert.DoesNotContain("Sub one", titles);
        Assert.DoesNotContain("Parse", titles);
    }

    [Fact]
    public void ByKind_GroupsMatchesWithCountsAndPaths()
    {
        var rows = Builder.Build(SpecParser.Parse(Spec), Query(SpecTodoViewMode.ByKind), new HashSet<string>());

        Assert.All(rows, g => Assert.True(g.IsGroupHeader));
        var subtasks = rows.Single(g => g.Key == SpecTodoItemViewModel.GroupKey(SpecItemKind.Subtask));
        Assert.Equal("1/2", subtasks.CounterText);
        Assert.All(subtasks.Children, c => Assert.Contains("›", c.PathText, StringComparison.Ordinal));
    }

    [Fact]
    public void Matches_SearchesTitleAndKindName()
    {
        var parse = SpecParser.Parse(Spec).AllItems().First(i => i.Title == "Parse");

        Assert.True(SpecTodoRowBuilder.Matches(parse, Query(search: " PARSE ")));
        Assert.True(SpecTodoRowBuilder.Matches(parse, Query(search: parse.Kind.DisplayName())));
        Assert.False(SpecTodoRowBuilder.Matches(parse, Query(search: "nothing")));
        Assert.False(SpecTodoRowBuilder.Matches(parse, Query(filter: SpecTodoFilter.Open)));
        Assert.True(SpecTodoRowBuilder.Matches(parse, Query(filter: SpecTodoFilter.Done)));
    }

    [Fact]
    public void CanLocate_FalseOnceStructureChanges()
    {
        var document = SpecParser.Parse(Spec);
        var parse = document.AllItems().First(i => i.Title == "Parse");
        Assert.True(SpecTodoRowBuilder.CanLocate(parse, document));

        new SpecEditor(document).Delete(document.AllItems().First(i => i.Title == "Sub one"));

        Assert.False(SpecTodoRowBuilder.CanLocate(parse, document));
    }
}

public class SpecFileTreeBuilderTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "paarde-tree");

    private static SpecFileOption Option(params string[] parts)
    {
        var path = Path.Combine([Root, .. parts]);
        return new SpecFileOption(path, SpecPaths.Display(path, Root));
    }

    private static (IReadOnlyList<SpecFileNodeViewModel> Nodes, int Shown) Build(
        IEnumerable<SpecFileOption> specs, string filter = "", IReadOnlySet<string>? collapsed = null) =>
        SpecFileTreeBuilder.Build(specs, Root, filter, collapsed ?? new HashSet<string>(), (_, _) => { });

    [Fact]
    public void FoldersBeforeFiles_AlphabeticalAtEveryLevel()
    {
        var (nodes, shown) = Build([Option("z.md"), Option("specs", "b", "tasks.md"), Option("a.md"), Option("specs", "a.md")]);

        Assert.Equal(4, shown);
        Assert.Equal(["specs", "a.md", "z.md"], nodes.Select(n => n.Name));
        Assert.Equal(["b", "a.md"], nodes[0].Children.Select(n => n.Name));
        Assert.Equal("specs/b", nodes[0].Children[0].Path);
    }

    [Fact]
    public void FilesOutsideTheFolder_GoUnderOtherFilesLast()
    {
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere.md");
        var (nodes, _) = Build([new SpecFileOption(outside, outside), Option("a.md")]);

        Assert.Equal(SpecFileTreeBuilder.OtherFilesPath, nodes[^1].Path);
        Assert.Equal(outside, Assert.Single(nodes[^1].Children).Name);
    }

    [Fact]
    public void Filter_CountsMatchesAndExpandsCollapsedFolders()
    {
        var collapsed = new HashSet<string> { "specs" };
        var specs = new[] { Option("specs", "plan.md"), Option("notes.md") };

        Assert.False(Build(specs, collapsed: collapsed).Nodes[0].IsExpanded);

        var (nodes, shown) = Build(specs, filter: " PLAN ", collapsed: collapsed);
        Assert.Equal(1, shown);
        Assert.True(Assert.Single(nodes).IsExpanded);
    }
}

public class SpecTodoWorkspaceStoreTests
{
    private static readonly string Dir = Path.Combine(Path.GetTempPath(), "paarde-ws");

    [Fact]
    public async Task For_SharesStateAcrossEquivalentPaths_AndSaveRoundTrips()
    {
        var settings = new FakeLocalSettingsService();
        var store = new SpecTodoWorkspaceStore(settings, NullLogger.Instance);
        Assert.False(store.IsLoaded);
        Assert.Throws<InvalidOperationException>(() => store.For(Dir));

        await store.LoadAsync();
        store.For(Dir).AutoSave = true;
        Assert.True(store.For(Dir + Path.DirectorySeparatorChar).AutoSave);
        await store.SaveAsync();

        var reloaded = new SpecTodoWorkspaceStore(settings, NullLogger.Instance);
        await reloaded.LoadAsync();
        Assert.True(reloaded.For(Dir).AutoSave);
    }

    [Fact]
    public async Task UnreadableOrUnwritableSettings_StartEmptyWithoutThrowing()
    {
        var store = new SpecTodoWorkspaceStore(new FailingSettings(), NullLogger.Instance);

        await store.LoadAsync();
        await store.SaveAsync();

        Assert.True(store.IsLoaded);
        Assert.False(store.For(Dir).AutoSave);
    }

    [Fact]
    public async Task SaveBeforeLoad_DoesNothing()
    {
        var settings = new FakeLocalSettingsService();
        await new SpecTodoWorkspaceStore(settings, NullLogger.Instance).SaveAsync();

        Assert.False(settings.Contains(SpecTodoSettingsKeys.Workspaces));
    }

    private sealed class FailingSettings : ILocalSettingsService
    {
        public Task<T?> ReadSettingAsync<T>(string key) => throw new IOException("locked");

        public Task SaveSettingAsync<T>(string key, T value) => throw new UnauthorizedAccessException("read-only");

        public Task RemoveSettingAsync(string key) => Task.CompletedTask;
    }
}

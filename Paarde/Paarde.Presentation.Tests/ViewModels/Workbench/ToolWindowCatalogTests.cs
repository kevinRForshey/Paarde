using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T1 (R2.2, R5.8, R9.1).
public class ToolWindowCatalogTests
{
    [Fact]
    public void ToolWindowIds_AreUnique() =>
        Assert.Equal(ToolWindowCatalog.All.Count, ToolWindowCatalog.All.Select(d => d.Id).Distinct().Count());

    [Fact]
    public void Shortcuts_HaveUniqueCommandsAndGestures()
    {
        Assert.Equal(ShellShortcuts.All.Count, ShellShortcuts.All.Select(s => s.CommandId).Distinct().Count());
        Assert.Equal(ShellShortcuts.All.Count, ShellShortcuts.All.Select(s => (s.Key, s.Modifiers)).Distinct().Count());
    }

    [Fact]
    public void EveryToolWindowShortcut_IsRegisteredWithTheSameText()
    {
        foreach (var descriptor in ToolWindowCatalog.All.Where(d => d.Shortcut is not null))
        {
            var shortcut = Assert.Single(ShellShortcuts.All, s => s.CommandId == ShellShortcuts.ToolWindow(descriptor.Id));
            Assert.Equal(descriptor.Shortcut, shortcut.Display);
        }
    }

    [Fact]
    public void EveryToolWindowShortcutCommand_NamesAToolWindow()
    {
        foreach (var shortcut in ShellShortcuts.All.Where(s => s.CommandId.StartsWith("toolWindow.", StringComparison.Ordinal)))
        {
            Assert.NotNull(ToolWindowCatalog.Find(shortcut.CommandId["toolWindow.".Length..]));
        }
    }

    [Fact]
    public void Strips_FollowTheCatalogSides()
    {
        Assert.Equal(["flow", "project", "specs", "git"], ToolWindowCatalog.All.Where(d => d.Side == ToolWindowSide.Left).Select(d => d.Id));
        Assert.All(ToolWindowCatalog.All.Where(d => d.Side == ToolWindowSide.Bottom), d => Assert.Equal(StripGroup.Bottom, d.Group));
    }
}

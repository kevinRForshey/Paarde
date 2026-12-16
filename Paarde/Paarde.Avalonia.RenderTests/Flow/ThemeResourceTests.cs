using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/clean-flow-ui R1.3: every {DynamicResource …} key the Avalonia views use must resolve in
// both themes. A key FluentAvaloniaTheme doesn't define (the old Fluent v1 "SystemControl…" brushes)
// fails silently: the divider, card or popup just draws nothing.
[Collection("Flow render")]
public partial class ThemeResourceTests(FlowRenderSession session)
{
    [Fact]
    public Task EveryDynamicResourceKey_ResolvesInLightAndDark() => session.RunAsync(() =>
    {
        var keys = UsedKeys();
        Assert.NotEmpty(keys);

        var missing = new List<string>();
        var app = Application.Current!;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            foreach (var (key, file) in keys)
            {
                if (!app.TryFindResource(key, theme, out _))
                {
                    missing.Add($"{theme}: {key} ({file})");
                }
            }
        }

        Assert.True(missing.Count == 0, "Unresolved theme resources:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
        return Task.CompletedTask;
    });

    // specs/passenger-style-shell R8.2/R8.3: every workbench token resolves in both themes, and the
    // accent-bound brushes really pick up the accent (a broken {DynamicResource} leaves them clear).
    [Fact]
    public Task EveryWorkbenchToken_ResolvesToAVisibleColour() => session.RunAsync(() =>
    {
        var path = Path.Combine(FindSourceRoot(), "Paarde.Avalonia", "Styles", "Workbench.axaml");
        var keys = LocalKeyPattern().Matches(File.ReadAllText(path)).Select(m => m.Groups[1].Value)
            .Where(k => k is not "Light" and not "Dark").Distinct().ToList();
        var problems = new List<string>();
        var app = Application.Current!;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            foreach (var key in keys)
            {
                if (!app.TryFindResource(key, theme, out var value))
                {
                    problems.Add($"{theme}: {key} is missing");
                }
                else if (value is global::Avalonia.Media.ISolidColorBrush { Color.A: 0 })
                {
                    problems.Add($"{theme}: {key} is transparent");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        return Task.CompletedTask;
    });

    // Keys defined by the views themselves (a page's own Resources) are left out: they resolve
    // from the page, not the application.
    private static List<(string Key, string File)> UsedKeys()
    {
        var root = Path.Combine(FindSourceRoot(), "Paarde.Avalonia");
        var files = Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        var localKeys = files.SelectMany(f => LocalKeyPattern().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();

        return [.. files
            .SelectMany(f => DynamicResourcePattern().Matches(File.ReadAllText(f))
                .Select(m => (Key: m.Groups[1].Value, File: Path.GetRelativePath(root, f))))
            .Where(k => !localKeys.Contains(k.Key))
            .DistinctBy(k => k.Key)];
    }

    private static string FindSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Paarde.Avalonia")) && File.Exists(Path.Combine(dir.FullName, "Paarde.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Couldn't find the source folder (Paarde.slnx) above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"\{DynamicResource\s+([A-Za-z0-9_.]+)\s*\}")]
    private static partial Regex DynamicResourcePattern();

    [GeneratedRegex(@"x:Key=""([A-Za-z0-9_.]+)""")]
    private static partial Regex LocalKeyPattern();
}

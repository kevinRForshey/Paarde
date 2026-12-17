namespace Paarde.Presentation.Tests;

// Paarde.Presentation holds no UI framework (docs/adr/0002), so it must never pick up a dependency on
// any Avalonia-family assembly. TextMateSharp was on this list until specs/winui-frontend moved
// SyntaxTokenizer here: it's a plain .NET grammar engine used for diff-row coloring, not a UI
// framework.
public class PresentationAssemblyReferenceTests
{
    private static readonly string[] _forbiddenPrefixes = ["Avalonia", "FluentAvalonia", "AvaloniaEdit"];

    [Fact]
    public void PresentationAssembly_ReferencesNoAvaloniaFamilyAssembly()
    {
        var presentationAssembly = typeof(PresentationAssemblyMarker).Assembly;

        var offending = presentationAssembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => _forbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(offending);
    }
}

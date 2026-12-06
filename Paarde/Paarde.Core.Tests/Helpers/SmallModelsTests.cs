using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.Services;

namespace Paarde.Core.Tests.Helpers;

// The small helpers and models nothing else exercises directly.
public class SmallModelsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeSmall_").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(DiffLineKind.Added, "+ ")]
    [InlineData(DiffLineKind.Removed, "- ")]
    [InlineData(DiffLineKind.Unchanged, "  ")]
    public void DiffLine_Prefix(DiffLineKind kind, string prefix)
    {
        Assert.Equal(prefix, new DiffLine(kind, "x").Prefix);
    }

    [Fact]
    public void AnthropicModelCatalog_ContainsTheDefault()
    {
        Assert.Contains(AnthropicModelCatalog.Models, m => m.Id == AnthropicModelCatalog.DefaultModelId);
        Assert.All(AnthropicModelCatalog.Models, m => Assert.False(string.IsNullOrWhiteSpace(m.DisplayName)));
    }

    [Fact]
    public void LanguageServerOptions_HasADefaultPerLanguage()
    {
        Assert.Equal(["csharp", "python", "typescript"], LanguageServerOptions.Defaults.Select(o => o.LanguageId));
        Assert.All(LanguageServerOptions.Defaults, o => Assert.False(o.ForceEnabled));
    }

    [Fact]
    public void FileContentReader_MissingOrUnreadableIsEmpty()
    {
        var file = Path.Combine(_root, "a.txt");
        File.WriteAllText(file, "hello");

        Assert.Equal("hello", FileContentReader.ReadOrEmpty(file));
        Assert.Equal(string.Empty, FileContentReader.ReadOrEmpty(Path.Combine(_root, "missing.txt")));
        Assert.Equal(string.Empty, FileContentReader.ReadOrEmpty(_root));
    }

    private sealed record Sample(string Name, int Count);

    [Fact]
    public void FileService_SavesReadsAndDeletes()
    {
        var service = new FileService();
        var folder = Path.Combine(_root, "nested");

        Assert.Null(service.Read<Sample>(folder, "s.json"));

        service.Save(folder, "s.json", new Sample("a", 2));

        Assert.Equal(new Sample("a", 2), service.Read<Sample>(folder, "s.json"));

        service.Delete(folder, "s.json");
        service.Delete(folder, null!);

        Assert.False(File.Exists(Path.Combine(folder, "s.json")));
    }
}

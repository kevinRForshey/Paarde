using Newtonsoft.Json.Linq;

using Paarde.Core.Services;

namespace Paarde.Core.Tests.Services;

// specs/token-optimization R4.
public class ContextExclusionServiceTests : IDisposable
{
    private readonly string _project = Directory.CreateTempSubdirectory("PaardeExclusionTests_").FullName;
    private readonly ContextExclusionService _sut = new();

    private string SettingsPath => Path.Combine(_project, ".claude", "settings.local.json");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_project, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder isn't a test failure.
        }
    }

    [Fact]
    public void Rules_DependOnTheProjectsLanguages()
    {
        Assert.Equal(["Read(./**/node_modules/**)"], _sut.RulesFor([]));
        Assert.Equal(
            ["Read(./**/node_modules/**)", "Read(./**/bin/**)", "Read(./**/obj/**)", "Read(./**/.venv/**)", "Read(./**/__pycache__/**)"],
            _sut.RulesFor(["csharp", "python", "typescript"]));
    }

    [Fact]
    public async Task Add_CreatesTheFile()
    {
        var added = await _sut.AddAsync(_project, ["Read(./**/obj/**)"]);

        Assert.Equal(["Read(./**/obj/**)"], added);
        Assert.Equal(["Read(./**/obj/**)"], Deny());
    }

    [Fact]
    public async Task Add_KeepsOtherSettings_AndReportsOnlyNewRules()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath,
            """{ "hooks": { "SessionStart": [] }, "permissions": { "allow": ["Bash(ls)"], "deny": ["Read(./**/obj/**)", "Read(./.env)"] } }""");

        var added = await _sut.AddAsync(_project, ["Read(./**/obj/**)", "Read(./**/bin/**)"]);

        Assert.Equal(["Read(./**/bin/**)"], added);
        var root = JObject.Parse(await File.ReadAllTextAsync(SettingsPath));
        Assert.NotNull(root["hooks"]?["SessionStart"]);
        Assert.Equal("Bash(ls)", root["permissions"]!["allow"]![0]!.Value<string>());
        Assert.Equal(["Read(./**/obj/**)", "Read(./.env)", "Read(./**/bin/**)"], Deny());
    }

    [Fact]
    public async Task Remove_TakesOutOnlyTheGivenRules()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, """{ "permissions": { "deny": ["Read(./.env)", "Read(./**/bin/**)"] } }""");

        await _sut.RemoveAsync(_project, ["Read(./**/bin/**)", "Read(./**/obj/**)"]);

        Assert.Equal(["Read(./.env)"], Deny());
    }

    [Fact]
    public async Task Remove_WithNoFile_DoesNothing()
    {
        await _sut.RemoveAsync(_project, ["Read(./**/bin/**)"]);

        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public async Task Add_LeavesAMalformedFileAlone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{ broken");

        await Assert.ThrowsAnyAsync<Newtonsoft.Json.JsonException>(() => _sut.AddAsync(_project, ["Read(./**/bin/**)"]));
        Assert.Equal("{ broken", await File.ReadAllTextAsync(SettingsPath));
    }

    private string[] Deny() =>
        JObject.Parse(File.ReadAllText(SettingsPath))["permissions"]!["deny"]!.Select(token => token.Value<string>()!).ToArray();
}

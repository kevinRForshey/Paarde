using System.Text.Json;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Services;

// Language-specific detection knowledge as data (file
// classification rules, default command templates) rather than branching code elsewhere, so a
// new language is a new private helper here, not a change to every caller. C# detection is
// solid (.csproj inspection, no full MSBuild evaluation needed for just these checks);
// Python/TypeScript are acknowledged first-pass heuristics, always correctable by
// hand-editing or adding a configuration.
public class RunConfigurationDetector : IRunConfigurationDetector
{
    private static readonly string[] PythonEntryPointFileNames = ["main.py", "app.py", "manage.py"];

    // specs/ease-of-use R5.4: the build/test commands for each kind of project, as data. A rule
    // matches on a marker file in the folder itself, or (for Deep markers) up to two levels down.
    private sealed record CheckRule(string Label, string[] Markers, string[] DeepMarkers, string BuildCommand, string TestCommand);

    private static readonly CheckRule[] CheckRules =
    [
        new(".NET", ["*.sln", "*.slnx"], ["*.csproj"], "dotnet build", "dotnet test"),
        new("Node", ["package.json"], [], "npm run build --if-present", "npm test"),
        new("Rust", ["Cargo.toml"], [], "cargo build", "cargo test"),
        new("Go", ["go.mod"], [], "go build ./...", "go test ./..."),
        new("Python", ["pyproject.toml", "setup.py", "requirements.txt"], [], string.Empty, "pytest"),
        new("Maven", ["pom.xml"], [], "mvn -q compile", "mvn -q test"),
        new("Gradle", ["build.gradle", "build.gradle.kts"], [], "./gradlew build -x test", "./gradlew test"),
    ];

    // specs/ease-of-use T18 (R5.4): the one detector also suggests check commands, for the Test
    // step, the Ready card and the quick run. Static: it needs nothing but the folder.
    public static IReadOnlyList<SuggestedChecks> DetectChecks(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return [];
        }

        return CheckRules
            .Where(rule => rule.Markers.Any(m => HasFile(folder, m, deep: false)) || rule.DeepMarkers.Any(m => HasFile(folder, m, deep: true)))
            .Select(rule => new SuggestedChecks(rule.Label, rule.BuildCommand, rule.TestCommand))
            .ToList();
    }

    private static bool HasFile(string folder, string pattern, bool deep)
    {
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = deep, MaxRecursionDepth = 2, IgnoreInaccessible = true };
            return Directory.EnumerateFiles(folder, pattern, options).Any();
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public IReadOnlyList<RunConfiguration> DetectConfigurations(IReadOnlyDictionary<string, string> languageRoots)
    {
        var configurations = new List<RunConfiguration>();

        if (languageRoots.TryGetValue("csharp", out var csharpRoot))
        {
            configurations.AddRange(DetectCSharpConfigurations(csharpRoot));
        }

        if (languageRoots.TryGetValue("python", out var pythonRoot))
        {
            configurations.AddRange(DetectPythonConfigurations(pythonRoot));
        }

        if (languageRoots.TryGetValue("typescript", out var typeScriptRoot))
        {
            configurations.AddRange(DetectTypeScriptConfigurations(typeScriptRoot));
        }

        return configurations;
    }

    // Every .csproj under the root is a candidate, pruning bin/obj/.git (same
    // "artifacts and VCS metadata don't count" convention FileTreeBuilder already applies
    // elsewhere), excluded if it looks like a test project and otherwise included if it declares
    // an Exe/WinExe OutputType or the web SDK.
    private static IEnumerable<RunConfiguration> DetectCSharpConfigurations(string csharpRoot)
    {
        foreach (var projectFilePath in EnumerateProjectFilesSafely(csharpRoot))
        {
            string projectFileContents;
            try
            {
                projectFileContents = File.ReadAllText(projectFilePath);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            if (IsTestProject(projectFilePath, projectFileContents) || !IsRunnableProject(projectFileContents))
            {
                continue;
            }

            var projectDirectory = Path.GetDirectoryName(projectFilePath)!;

            yield return new RunConfiguration(
                Id: Guid.NewGuid().ToString(),
                Name: Path.GetFileNameWithoutExtension(projectFilePath),
                LanguageId: "csharp",
                WorkingDirectoryPath: projectDirectory,
                ProjectRelativePath: Path.GetRelativePath(csharpRoot, projectFilePath),
                BuildCommand: $"dotnet build {ShellArgumentQuoting.Quote(projectFilePath)}",
                RunCommand: $"dotnet run --project {ShellArgumentQuoting.Quote(projectFilePath)}",
                IsAutoDetected: true);
        }
    }

    private static bool IsTestProject(string projectFilePath, string projectFileContents)
    {
        var fileName = Path.GetFileName(projectFilePath);

        return fileName.EndsWith(".Tests.csproj", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".Test.csproj", StringComparison.OrdinalIgnoreCase)
            || projectFileContents.Contains("<IsTestProject>true</IsTestProject>", StringComparison.OrdinalIgnoreCase)
            || projectFileContents.Contains("Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsRunnableProject(string projectFileContents) =>
        projectFileContents.Contains("<OutputType>Exe</OutputType>", StringComparison.OrdinalIgnoreCase)
        || projectFileContents.Contains("<OutputType>WinExe</OutputType>", StringComparison.OrdinalIgnoreCase)
        || projectFileContents.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> EnumerateProjectFilesSafely(string csharpRoot)
    {
        try
        {
            return Directory.EnumerateFiles(csharpRoot, "*.csproj", SearchOption.AllDirectories)
                .Where(path => !IsUnderIgnoredDirectory(csharpRoot, path))
                .ToList();
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static readonly string[] IgnoredDirectoryNames = ["bin", "obj", ".git"];

    private static bool IsUnderIgnoredDirectory(string root, string path)
    {
        var relativePath = Path.GetRelativePath(root, path);
        var segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return segments.Any(segment => IgnoredDirectoryNames.Contains(segment, StringComparer.OrdinalIgnoreCase));
    }

    // Best-effort, not recursive - zero candidates (requiring the user to add one by hand)
    // is an acceptable outcome, not a bug.
    private static IEnumerable<RunConfiguration> DetectPythonConfigurations(string pythonRoot)
    {
        foreach (var fileName in PythonEntryPointFileNames)
        {
            var filePath = Path.Combine(pythonRoot, fileName);
            if (!File.Exists(filePath))
            {
                continue;
            }

            yield return new RunConfiguration(
                Id: Guid.NewGuid().ToString(),
                Name: Path.GetFileNameWithoutExtension(fileName),
                LanguageId: "python",
                WorkingDirectoryPath: pythonRoot,
                ProjectRelativePath: fileName,
                BuildCommand: string.Empty,
                RunCommand: $"python \"{fileName}\"",
                IsAutoDetected: true);
        }
    }

    // One candidate per root (not per script) - a dev/start entry (preferring dev) becomes
    // the run command, a build entry becomes the build command. No candidate at all if neither dev
    // nor start exists, since a build command with nothing to run isn't useful on its own.
    private static IEnumerable<RunConfiguration> DetectTypeScriptConfigurations(string typeScriptRoot)
    {
        var packageJsonPath = Path.Combine(typeScriptRoot, "package.json");
        if (!File.Exists(packageJsonPath))
        {
            yield break;
        }

        string packageJsonContents;
        try
        {
            packageJsonContents = File.ReadAllText(packageJsonPath);
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        JsonElement root;
        try
        {
            root = JsonDocument.Parse(packageJsonContents).RootElement;
        }
        catch (JsonException)
        {
            yield break;
        }

        if (!root.TryGetProperty("scripts", out var scripts) || scripts.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        var hasDev = scripts.TryGetProperty("dev", out _);
        var hasStart = scripts.TryGetProperty("start", out _);
        var hasBuild = scripts.TryGetProperty("build", out _);

        if (!hasDev && !hasStart)
        {
            yield break;
        }

        var packageName = root.TryGetProperty("name", out var nameProperty) && nameProperty.ValueKind == JsonValueKind.String
            ? nameProperty.GetString()
            : null;

        yield return new RunConfiguration(
            Id: Guid.NewGuid().ToString(),
            Name: string.IsNullOrWhiteSpace(packageName) ? Path.GetFileName(typeScriptRoot) : packageName!,
            LanguageId: "typescript",
            WorkingDirectoryPath: typeScriptRoot,
            ProjectRelativePath: "package.json",
            BuildCommand: hasBuild ? "npm run build" : string.Empty,
            RunCommand: hasDev ? "npm run dev" : "npm start",
            IsAutoDetected: true);
    }
}

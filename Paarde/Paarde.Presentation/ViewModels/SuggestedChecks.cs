namespace Paarde.Presentation.ViewModels;

// Build/test commands Paarde suggests for a project it recognizes.
public sealed record SuggestedChecks(string Label, string BuildCommand, string TestCommand)
{
    public string Display => string.Join("  ·  ", new[] { BuildCommand, TestCommand }.Where(c => c.Length > 0));

    public static IReadOnlyList<SuggestedChecks> Detect(string? folder)
    {
        var found = new List<SuggestedChecks>();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return found;
        }

        bool Has(string pattern) => Directory.EnumerateFiles(folder, pattern, SearchOption.TopDirectoryOnly).Any();
        bool HasDeep(string pattern)
        {
            try
            {
                return Directory.EnumerateFiles(folder, pattern, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Any();
            }
            catch (IOException)
            {
                return false;
            }
        }

        if (Has("*.sln") || Has("*.slnx") || HasDeep("*.csproj"))
        {
            found.Add(new SuggestedChecks(".NET", "dotnet build", "dotnet test"));
        }

        if (Has("package.json"))
        {
            found.Add(new SuggestedChecks("Node", "npm run build --if-present", "npm test"));
        }

        if (Has("Cargo.toml"))
        {
            found.Add(new SuggestedChecks("Rust", "cargo build", "cargo test"));
        }

        if (Has("go.mod"))
        {
            found.Add(new SuggestedChecks("Go", "go build ./...", "go test ./..."));
        }

        if (Has("pyproject.toml") || Has("setup.py") || Has("requirements.txt"))
        {
            found.Add(new SuggestedChecks("Python", string.Empty, "pytest"));
        }

        if (Has("pom.xml"))
        {
            found.Add(new SuggestedChecks("Maven", "mvn -q compile", "mvn -q test"));
        }

        if (Has("build.gradle") || Has("build.gradle.kts"))
        {
            found.Add(new SuggestedChecks("Gradle", "./gradlew build -x test", "./gradlew test"));
        }

        return found;
    }
}

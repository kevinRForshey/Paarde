using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeRtkService : IRtkService
{
    private static readonly CommandResult Ok = new(0, string.Empty, string.Empty, TimeSpan.Zero);

    public bool Installed { get; set; } = true;

    public bool Configured { get; set; }

    public CommandResult InstallResult { get; set; } = Ok;

    public CommandResult ConfigureResult { get; set; } = Ok;

    public List<string> Calls { get; } = [];

    public string? InstallCommand { get; set; } = "brew install rtk";

    public bool IsInstalled() => Installed;

    public Task<bool> IsConfiguredAsync() => Task.FromResult(Configured);

    public Task<CommandResult> InstallAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("install");
        Installed = InstallResult.Succeeded;
        return Task.FromResult(InstallResult);
    }

    public Task<CommandResult> ConfigureAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("configure");
        Configured = ConfigureResult.Succeeded;
        return Task.FromResult(ConfigureResult);
    }

    public Task<CommandResult> RemoveConfigurationAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("remove");
        Configured = false;
        return Task.FromResult(Ok);
    }
}

public class FakeContextExclusionService : IContextExclusionService
{
    public Dictionary<string, List<string>> RulesByProject { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string> RulesFor(IEnumerable<string> languages) =>
        ["Read(./**/node_modules/**)", .. languages.Contains("csharp") ? new[] { "Read(./**/bin/**)" } : []];

    public Task<IReadOnlyList<string>> AddAsync(string projectPath, IReadOnlyList<string> rules)
    {
        var existing = RulesByProject.TryGetValue(projectPath, out var list) ? list : RulesByProject[projectPath] = [];
        var added = rules.Where(rule => !existing.Contains(rule)).ToList();
        existing.AddRange(added);
        return Task.FromResult<IReadOnlyList<string>>(added);
    }

    public Task RemoveAsync(string projectPath, IReadOnlyList<string> rules)
    {
        if (RulesByProject.TryGetValue(projectPath, out var list))
        {
            list.RemoveAll(rules.Contains);
        }

        return Task.CompletedTask;
    }
}

public class FakeTokenOptimizationService : ITokenOptimizationService
{
    public List<string> Calls { get; } = [];

    public HashSet<TokenOptimizer> Failing { get; } = [];

    public Task<TokenOptimizerOutcome> EnableAsync(TokenOptimizer optimizer, string? projectPath, CancellationToken cancellationToken = default)
    {
        Calls.Add($"on {optimizer} {projectPath}".TrimEnd());
        return Task.FromResult(new TokenOptimizerOutcome(!Failing.Contains(optimizer), $"{optimizer} on"));
    }

    public Task<TokenOptimizerOutcome> DisableAsync(TokenOptimizer optimizer, CancellationToken cancellationToken = default)
    {
        Calls.Add($"off {optimizer}");
        return Task.FromResult(new TokenOptimizerOutcome(true, $"{optimizer} off"));
    }
}

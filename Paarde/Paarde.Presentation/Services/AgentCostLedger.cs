using Paarde.Core.Models;
using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Services;

// specs/ease-of-use R6.3: what the agent cost in this app session, per spec and per project. In
// memory only; keeping totals across restarts is out of scope.
public sealed class AgentCostLedger
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AgentCostTotal> _byProject = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AgentCostTotal> _bySpec = new(StringComparer.Ordinal);

    public event EventHandler? Changed;

    public void Add(string? projectFolder, string? specPath, LlmRunResult result)
    {
        if (string.IsNullOrWhiteSpace(projectFolder))
        {
            return;
        }

        lock (_gate)
        {
            Accumulate(_byProject, Key(projectFolder), result);
            if (!string.IsNullOrWhiteSpace(specPath))
            {
                Accumulate(_bySpec, Key(specPath), result);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public AgentCostTotal ForProject(string? folder) => Get(_byProject, folder);

    public AgentCostTotal ForSpec(string? path) => Get(_bySpec, path);

    private AgentCostTotal Get(Dictionary<string, AgentCostTotal> map, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return AgentCostTotal.None;
        }

        lock (_gate)
        {
            return map.TryGetValue(Key(key), out var total) ? total : AgentCostTotal.None;
        }
    }

    private static void Accumulate(Dictionary<string, AgentCostTotal> map, string key, LlmRunResult result)
    {
        var total = map.TryGetValue(key, out var existing) ? existing : AgentCostTotal.None;
        map[key] = total.Plus(result);
    }

    private static string Key(string path) => path.Trim().TrimEnd('/', '\\');
}

public sealed record AgentCostTotal(int Runs, double? CostUsd, long InputTokens, long OutputTokens)
{
    public static AgentCostTotal None { get; } = new(0, null, 0, 0);

    // Cost stays null until a run reports one, so a runner without cost never shows "$0" (R6.4).
    public AgentCostTotal Plus(LlmRunResult result) => new(
        Runs + 1,
        result.TotalCostUsd is { } cost ? (CostUsd ?? 0) + cost : CostUsd,
        InputTokens + (result.InputTokens ?? 0),
        OutputTokens + (result.OutputTokens ?? 0));

    // "3 agent runs · $0.12 · 12.3k in / 1.1k out"; empty before the first run.
    public string Display
    {
        get
        {
            if (Runs == 0)
            {
                return string.Empty;
            }

            var runs = Runs == 1 ? "1 agent run" : $"{Runs} agent runs";
            var usage = UsageFormatter.Format(
                CostUsd,
                InputTokens + OutputTokens > 0 ? InputTokens : null,
                InputTokens + OutputTokens > 0 ? OutputTokens : null,
                null);
            return usage.Length == 0 ? runs : $"{runs} · {usage}";
        }
    }
}

using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

public class AgentCostLedgerTests
{
    private static LlmRunResult Run(double? cost, int? input = null, int? output = null) =>
        new() { Success = true, TotalCostUsd = cost, InputTokens = input, OutputTokens = output };

    [Fact]
    public void TotalsAddUpPerProjectAndPerSpec()
    {
        var ledger = new AgentCostLedger();

        ledger.Add("/repo", "/repo/specs/a/tasks.md", Run(0.10, 1000, 100));
        ledger.Add("/repo/", null, Run(0.05, 500, 50));
        ledger.Add("/other", "/other/specs/b/tasks.md", Run(1.00));

        var project = ledger.ForProject("/repo");
        Assert.Equal(2, project.Runs);
        Assert.Equal(0.15, project.CostUsd!.Value, 6);
        Assert.Equal(1500, project.InputTokens);
        Assert.Equal(1, ledger.ForSpec("/repo/specs/a/tasks.md").Runs);
        Assert.Equal(AgentCostTotal.None, ledger.ForSpec("/repo/specs/zzz/tasks.md"));
    }

    [Fact]
    public void ARunnerWithoutCostNeverShowsACost()
    {
        var ledger = new AgentCostLedger();

        ledger.Add("/repo", null, Run(null, 200, 20));
        ledger.Add("/repo", null, Run(null));

        Assert.Null(ledger.ForProject("/repo").CostUsd);
        Assert.Equal("2 agent runs · 200 in / 20 out", ledger.ForProject("/repo").Display);
    }

    [Fact]
    public void NoProjectIsNotRecorded()
    {
        var ledger = new AgentCostLedger();
        var changed = 0;
        ledger.Changed += (_, _) => changed++;

        ledger.Add(null, null, Run(1));

        Assert.Equal(0, changed);
        Assert.Equal(string.Empty, ledger.ForProject(null).Display);
    }

    [Fact]
    public async Task RecordingRunner_CountsEveryRunAndTheOpenSpecInThatProject()
    {
        var ledger = new AgentCostLedger();
        var inner = new FakeLlmRunner { ResultToReturn = Run(0.02) };
        var spec = new FakeFlowSpecSource { OpenSpecPath = "/repo/specs/demo/tasks.md" };
        var runner = new CostRecordingRunner(inner, ledger, () => spec);

        var result = await runner.RunPromptAsync("p", "/repo");
        await runner.RunPromptAsync("p", "/repo-two");

        Assert.Same(inner.ResultToReturn, result);
        Assert.Equal(1, ledger.ForProject("/repo").Runs);
        Assert.Equal(1, ledger.ForSpec("/repo/specs/demo/tasks.md").Runs);
        Assert.Equal(1, ledger.ForProject("/repo-two").Runs);
    }
}

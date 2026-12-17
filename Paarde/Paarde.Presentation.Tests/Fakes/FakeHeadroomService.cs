using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeHeadroomService : IHeadroomService
{
    public bool IsInstalledResult { get; set; } = true;

    public bool IsUvAvailableResult { get; set; } = true;

    public HeadroomHealthResult HealthResult { get; set; } = new(0, []);

    public bool IsProjectWiredResult { get; set; } = true;

    public CommandResult InstallResult { get; set; } = new(0, string.Empty, string.Empty, TimeSpan.Zero);

    public CommandResult RunInitClaudeResult { get; set; } = new(0, string.Empty, string.Empty, TimeSpan.Zero);

    public string? VersionResult { get; set; } = "0.45.0";

    // Each IsProxyReadyAsync call dequeues the next answer; once empty, ProxyReadyResult.
    public Queue<bool> ProxyReadySequence { get; } = new();

    public bool ProxyReadyResult { get; set; }

    public bool StartProxySucceeds { get; set; } = true;

    public int StartProxyCallCount { get; private set; }

    public int StoppedProxyCount { get; private set; }

    public int InstallCallCount { get; private set; }

    public List<string> InitClaudeProjectPaths { get; } = new();

    public bool IsInstalled() => IsInstalledResult;

    public bool IsUvAvailable() => IsUvAvailableResult;

    public Task<HeadroomHealthResult> CheckHealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(HealthResult);

    public Task<bool> IsProjectWiredAsync(string projectPath) => Task.FromResult(IsProjectWiredResult);

    // Runs during InstallAsync, e.g. to make IsInstalled() true afterwards.
    public Action? OnInstall { get; set; }

    public Task<CommandResult> InstallAsync(CancellationToken cancellationToken = default)
    {
        InstallCallCount++;
        OnInstall?.Invoke();
        return Task.FromResult(InstallResult);
    }

    public Task<CommandResult> RunInitClaudeAsync(string projectPath, CancellationToken cancellationToken = default)
    {
        InitClaudeProjectPaths.Add(projectPath);
        return Task.FromResult(RunInitClaudeResult);
    }

    public Task<string?> GetVersionAsync(CancellationToken cancellationToken = default) => Task.FromResult(IsInstalledResult ? VersionResult : null);

    public Task<bool> IsProxyReadyAsync(int port, CancellationToken cancellationToken = default) =>
        Task.FromResult(ProxyReadySequence.Count > 0 ? ProxyReadySequence.Dequeue() : ProxyReadyResult);

    public IDisposable? StartProxy(int port)
    {
        StartProxyCallCount++;
        return StartProxySucceeds ? new StopTracker(this) : null;
    }

    private sealed class StopTracker(FakeHeadroomService owner) : IDisposable
    {
        public void Dispose() => owner.StoppedProxyCount++;
    }
}

using Paarde.Core.Contracts.Services;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/ease-of-use R3.3–R3.5 (design §3). Built on the existing undo machinery: the files come
// back through IApplyOrchestrationService.TryUndoLastApply, which restores the most recent apply.
public sealed class FlowUndoService : IFlowUndoService
{
    private readonly IApplyOrchestrationService _apply;
    private readonly IDialogService _dialogs;
    private readonly IFlowSpecSource _spec;
    private readonly IFlowCoordinator _coordinator;

    public FlowUndoService(IApplyOrchestrationService apply, IDialogService dialogs, IFlowSpecSource spec, IFlowCoordinator coordinator)
    {
        _apply = apply;
        _dialogs = dialogs;
        _spec = spec;
        _coordinator = coordinator;
        coordinator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath))
            {
                Clear();
            }
        };
    }

    public FlowUndoBatch? Batch { get; private set; }

    public bool HasBatch => Batch is not null;

    public event EventHandler? Changed;

    public void Record(IReadOnlyList<string> files, string? specPath)
    {
        if (files.Count == 0)
        {
            return;
        }

        Batch = new FlowUndoBatch(files.ToList(), [], specPath);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void AddTickedTasks(IReadOnlyList<string> taskIds)
    {
        if (Batch is null || taskIds.Count == 0)
        {
            return;
        }

        Batch = Batch with { TaskIds = Batch.TaskIds.Concat(taskIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (Batch is null)
        {
            return;
        }

        Batch = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<FlowUndoOutcome?> UndoAsync()
    {
        if (Batch is not { } batch)
        {
            return null;
        }

        var files = string.Join("\n", batch.Files.Take(12).Select(f => "• " + f))
            + (batch.Files.Count > 12 ? $"\n…and {batch.Files.Count - 12} more" : string.Empty);
        var tasks = batch.TaskIds.Count == 0 ? string.Empty : $"\n\n{string.Join(", ", batch.TaskIds)} will be unticked in the task list.";
        var confirmed = await _dialogs.ConfirmAsync(
            "Undo these changes?",
            $"These files go back to how they were before the agent's changes were applied:\n\n{files}{tasks}",
            "Undo changes",
            "Keep them");
        if (!confirmed)
        {
            return null;
        }

        if (!_apply.TryUndoLastApply(_coordinator.WorkingDirectoryPath, out var result))
        {
            Clear();
            return new FlowUndoOutcome(0, 0, 0, "There was nothing left to undo.");
        }

        var unticked = await UntickAsync(batch);
        Clear();
        var message = result.FailedCount == 0
            ? $"Undid the changes to {Files(result.SucceededCount)}."
            : $"Undid {Files(result.SucceededCount)}; {Files(result.FailedCount)} couldn't be restored: {string.Join(", ", result.FailedFiles.Select(f => f.FilePath))}.";
        if (unticked > 0)
        {
            message += $" Unticked {string.Join(", ", batch.TaskIds)}.";
        }

        return new FlowUndoOutcome(result.SucceededCount, result.FailedCount, unticked, message);
    }

    // The open spec unticks through its editor so the Spec step sees it; a spec that isn't open
    // (a quick run's plan) is edited on disk.
    private async Task<int> UntickAsync(FlowUndoBatch batch)
    {
        if (batch.TaskIds.Count == 0)
        {
            return 0;
        }

        try
        {
            if (batch.SpecPath is null || SamePath(batch.SpecPath, _spec.OpenSpecPath))
            {
                return await _spec.MarkTasksOpenAsync(batch.TaskIds);
            }

            return QuickSpec.MarkOpen(batch.SpecPath, batch.TaskIds);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static bool SamePath(string a, string? b) =>
        b is not null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string Files(int count) => $"{count} file{(count == 1 ? "" : "s")}";
}

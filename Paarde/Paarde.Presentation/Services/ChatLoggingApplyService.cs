using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.ViewModels;

namespace Paarde.Presentation.Services;

// specs/code-mode T17 (R8.2.2): the Code session's apply service, noting which files each apply and
// undo touched in the session's AgentChatLog. Everything else is the inner service's.
public sealed class ChatLoggingApplyService(IApplyOrchestrationService inner, AgentChatLog log) : IApplyOrchestrationService
{
    public ApplyPreview Preview(IReadOnlyList<ProposedFileChangeViewModel> files, string workingDirectoryPath) =>
        inner.Preview(files, workingDirectoryPath);

    public ApplyBatchResult ApplySelected(IReadOnlyList<ProposedFileChangeViewModel> files, string workingDirectoryPath, bool allowProtectedPaths = false, bool stageAppliedFiles = true)
    {
        var result = inner.ApplySelected(files, workingDirectoryPath, allowProtectedPaths, stageAppliedFiles);
        log.RecordApplied(result.Results.Where(r => r.Outcome == FileApplyOutcome.Applied).Select(r => r.FilePath).ToList());
        return result;
    }

    public bool TryUndoLastApply(string workingDirectoryPath, out RevertResult result)
    {
        if (!inner.TryUndoLastApply(workingDirectoryPath, out result))
        {
            return false;
        }

        log.RecordUndone(result.Results.Select(r => r.FilePath).ToList());
        return true;
    }

    public RevertResult RevertAllApplied(string workingDirectoryPath)
    {
        var result = inner.RevertAllApplied(workingDirectoryPath);
        log.RecordRevertedAll();
        return result;
    }
}

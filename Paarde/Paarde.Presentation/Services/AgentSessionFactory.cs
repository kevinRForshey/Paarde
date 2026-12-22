using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Prompt;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Services;

// specs/code-mode T4 (R5.8, R5.9), design §4. Puts the two agent sessions together.
public sealed class AgentSessionFactory(IServiceProvider services)
{
    // The Spec session is the existing singletons, so the spec pipeline (Build, Test, trace, Verify,
    // IPromptLauncher) keeps its constructor dependencies and can't see a Code-mode result.
    public AgentSession CreateSpec() => new(
        WorkMode.Spec,
        services.GetRequiredService<PromptViewModel>(),
        services.GetRequiredService<TutorialViewModel>(),
        services.GetRequiredService<CodeReviewViewModel>(),
        services.GetRequiredService<IPromptResultStore>());

    // The Code session gets its own result store, and a RunSessionStore over it (the shared one reads
    // the Spec store when it saves). ActivatorUtilities passes these in and takes every other
    // dependency from DI, so the Code session shares the runner, settings, review policy, backups and
    // apply history. It has no IPromptLauncher registration, so the flow can't prefill it.
    public AgentSession CreateCode()
    {
        var results = new PromptResultStore();
        var runSessions = new RunSessionStore(
            services.GetRequiredService<IFileService>(),
            results,
            services.GetRequiredService<IApplyHistoryLog>(),
            ServiceCollectionExtensions.SessionsFolder(services),
            WorkMode.Code);

        var prompt = ActivatorUtilities.CreateInstance<PromptViewModel>(services, results, runSessions, PromptSessionOptions.Code);
        prompt.Context = ActivatorUtilities.CreateInstance<PromptContextChipsViewModel>(services);
        // The prompt follows IWorkingDirectoryContext.Changed; a session made after the project was
        // opened starts on it too (Code is built on the first switch to Code mode).
        if (services.GetRequiredService<IWorkingDirectoryContext>().CurrentPath is { Length: > 0 } folder)
        {
            prompt.WorkingDirectoryPath = folder;
        }

        // T14 (R5.5, R5.9): applies go through their own ApplyOrchestrationService, recorded against
        // the Code run and pushed onto the trace stack untraced, so they never reach a spec's trace.
        var apply = ActivatorUtilities.CreateInstance<ApplyOrchestrationService>(
            services, runSessions, (ITraceStore)new UntracedTraceStore(services.GetRequiredService<ITraceStore>()));
        var chat = new AgentChatLog();
        chat.Watch(prompt);
        var review = ActivatorUtilities.CreateInstance<TutorialViewModel>(services, results, (IApplyOrchestrationService)new ChatLoggingApplyService(apply, chat));
        var codeReview = ActivatorUtilities.CreateInstance<CodeReviewViewModel>(services, review, results, runSessions);

        return new AgentSession(WorkMode.Code, prompt, review, codeReview, results, chat);
    }
}

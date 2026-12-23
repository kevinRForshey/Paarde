using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Git;
using Paarde.Core.Readiness;
using Paarde.Core.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;
using Paarde.Presentation.ViewModels.Readiness;
using Paarde.Presentation.ViewModels.Review;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation;

// The Core + Presentation service graph every front end shares, registered
// identically by each host. Deliberately excludes anything a host has to supply itself - IUiDispatcher,
// INavigationService, IThemeSelectorService, IWindowAppearanceService, IDialogService, the pickers,
// page/navigation-view services, the shell view model, views - and the
// services.Configure<LocalSettingsOptions>(...) binding, which needs a configuration package
// Presentation doesn't take.
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPaardePresentation(this IServiceCollection services)
    {
        // Services
        services.AddSingleton<ILocalSettingsService, LocalSettingsService>();
        services.AddSingleton<ISecureStorageService, SecureStorageService>();
        services.AddSingleton<ClaudeCliOptionsProvider>();
        services.AddSingleton<AnthropicApiOptionsProvider>();

        // ILlmRunner itself resolves to LlmRunnerSelector, which picks between
        // these two concrete runners per-call based on the Settings page's runner choice - see
        // LlmRunnerSelector's own comment. Each concrete runner is built directly (not also
        // registered as ILlmRunner) so there's no ambiguity over which one DI would hand to a
        // constructor that asked for "the" ILlmRunner.
        services.AddSingleton(sp => new ClaudeCliRunner(sp.GetRequiredService<ClaudeCliOptionsProvider>().GetOptionsAsync));
        services.AddSingleton(sp => new AnthropicApiRunner(sp.GetRequiredService<AnthropicApiOptionsProvider>().GetOptionsAsync));
        // HeadroomRoutingRunner sits outside the selector so routing applies to whichever runner is
        // picked (specs/headroom-setup-flow R3).
        // CostRecordingRunner is outermost so every run, whoever starts it, reaches the ledger
        // (specs/ease-of-use T21). The spec source is resolved per run: it depends on ILlmRunner.
        // ActivityTrackingRunner wraps it all so the shell's spinner shows for every agent call.
        services.AddSingleton<AgentCostLedger>();
        services.AddSingleton<IBackgroundActivity, BackgroundActivity>();
        services.AddSingleton<ILlmRunner>(sp => new ActivityTrackingRunner(new CostRecordingRunner(
            new HeadroomRoutingRunner(
                sp.GetRequiredService<ILocalSettingsService>(),
                sp.GetRequiredService<IHeadroomProxyManager>(),
                new LlmRunnerSelector(
                    sp.GetRequiredService<ILocalSettingsService>(),
                    sp.GetRequiredService<ClaudeCliRunner>(),
                    sp.GetRequiredService<AnthropicApiRunner>())),
            sp.GetRequiredService<AgentCostLedger>(),
            () => sp.GetService<IFlowSpecSource>()),
            sp.GetRequiredService<IBackgroundActivity>()));
        services.AddSingleton<IPromptResultStore, PromptResultStore>();
        services.AddSingleton<IPromptTemplateProvider, PromptTemplateProvider>();
        services.AddTransient<IFileChangeApplyService, FileChangeApplyService>();
        services.AddSingleton<IApplyBackupStore, ApplyBackupStore>();
        services.AddSingleton<IApplyHistoryStore, ApplyHistoryStore>();
        services.AddSingleton<ITraceStore, TraceStore>();
        services.AddSingleton<IWorkingTreeSnapshot, WorkingTreeSnapshot>();
        services.AddSingleton<ManualTaskService>();
        services.AddSingleton<IApplyHistoryLog, ApplyHistoryLog>();

        // Persists each run to %AppData%/<ApplicationDataFolder>/Sessions/*.json - reads
        // the same LocalSettingsOptions.ApplicationDataFolder LocalSettingsService uses (rather
        // than hardcoding a second copy of that folder name) so a user-configured data folder
        // covers sessions too.
        services.AddSingleton<IRunSessionStore>(sp => new RunSessionStore(
            sp.GetRequiredService<IFileService>(),
            sp.GetRequiredService<IPromptResultStore>(),
            sp.GetRequiredService<IApplyHistoryLog>(),
            SessionsFolder(sp)));

        services.AddTransient<IGitStatusService, GitStatusService>();
        services.AddTransient<IBuildTestRunner, ProcessCommandRunner>();
        services.AddTransient<IHeadroomService>(sp => new HeadroomService(sp.GetRequiredService<IBuildTestRunner>()));
        services.AddSingleton<IHeadroomProxyManager>(sp => new HeadroomProxyManager(sp.GetRequiredService<IHeadroomService>()));
        services.AddTransient<HeadroomSetupViewModel>();
        services.AddTransient<IHeadroomCoordinator, HeadroomCoordinator>();
        services.AddSingleton<IHeadroomStatusStore, HeadroomStatusStore>();
        services.AddTransient<IHeadroomPromptSnoozeStore, HeadroomPromptSnoozeStore>();

        // specs/token-optimization: the toolbar's "Save tokens" checkbox.
        services.AddTransient<IRtkService>(sp => new RtkService(sp.GetRequiredService<IBuildTestRunner>()));
        services.AddTransient<IContextExclusionService, ContextExclusionService>();
        services.AddTransient<ITokenOptimizationService, TokenOptimizationService>();
        services.AddSingleton<TokenSaverViewModel>();

        // Singleton so its per-working-directory TF-IDF index survives across
        // prompts in the same session instead of re-tokenizing the whole project on every
        // "Suggest relevant files" click.
        services.AddSingleton<ICodebaseIndexService, TfIdfCodebaseIndexService>();

        // Epic 17/Epic 18: singleton, not transient
        // like the per-call runners above - ILanguageServerSessionManager owns zero-or-more
        // long-lived per-language server processes tied to Explorer's current working
        // directory, started/stopped by ExplorerViewModel rather than spun up fresh per call.
        services.AddSingleton<LanguageServerOptionsProvider>();
        services.AddSingleton<IProjectTypeDetector, ProjectTypeDetector>();
        services.AddSingleton<ILanguageServerSessionManager>(sp => new LanguageServerSessionManager(
            sp.GetRequiredService<IProjectTypeDetector>(),
            sp.GetRequiredService<LanguageServerOptionsProvider>().GetOptionsAsync,
            logger: sp.GetRequiredService<ILogger<LanguageServerSessionManager>>()));

        // Subscribes to ILanguageServerSessionManager directly
        // (not relayed through ExplorerViewModel), so it has to be a singleton constructed
        // before any page navigates anywhere - WorkbenchDockViewModel's own eager construction
        // (via the shell view model) is what actually guarantees that, the same way
        // RunPanelViewModel already guarantees it for Build/Run.
        services.AddSingleton<IDiagnosticsAggregator, DiagnosticsAggregator>();

        // RunConfigurationsProvider/RunPanelViewModel are
        // singletons for the same reason ILanguageServerSessionManager above is - they back
        // the shell's persistent toolbar, not any one page.
        services.AddSingleton<IRunConfigurationDetector, RunConfigurationDetector>();
        services.AddSingleton<RunConfigurationsProvider>();

        // RunPanelViewModel starts processes through
        // this instead of the retired IRunProcessManager - singleton because it owns at most
        // one long-lived PTY-backed process at a time, the same ownership shape
        // ILanguageServerSessionManager has for its per-language server processes.
        services.AddSingleton<IPtyProcessManager, PtyProcessManager>();

        // TerminalViewModel gets its own, separately keyed
        // PtyProcessManager instance rather than sharing RunPanelViewModel's - Run's
        // persistent toolbar and the Terminal page are independent features (same as the
        // pre-epic IRunProcessManager/ITerminalCommandRunner split), so a command typed into
        // one must not stop or report status for whatever's running in the other.
        services.AddKeyedSingleton<IPtyProcessManager, PtyProcessManager>(TerminalViewModel.PtyProcessManagerKey);
        services.AddSingleton<IWorkingDirectoryContext, WorkingDirectoryContext>();

        // specs/enforced-code-review: one policy for the whole app, and one question cache.
        services.AddSingleton<IReviewPolicyProvider, ReviewPolicyProvider>();
        services.AddSingleton<IReviewQuestionService, ReviewQuestionService>();
        services.AddSingleton<SpecApprovalChecks>();
        services.AddSingleton<IActiveEditorContext, ActiveEditorContext>();
        services.AddSingleton<RunPanelViewModel>();
        services.AddSingleton<StatusBarViewModel>();

        // Promoted from AddTransient so the Terminal page and
        // the workbench dock's Terminal tab share the exact same instance/session - see this
        // class's own remark.
        services.AddSingleton<TerminalViewModel>();
        services.AddSingleton<WorkbenchDockViewModel>();

        // Quick Open and the command palette - reachable from anywhere via
        // the shell's global key bindings, so each must be one instance, not one per page
        // navigation.
        services.AddSingleton<QuickOpenViewModel>();
        services.AddSingleton<CommandPaletteViewModel>();

        // Spec ToDo - a singleton like TerminalViewModel so pending changes and the file watcher
        // survive navigating away, and the command palette's Save/Reload reach the same instance.
        services.AddSingleton<SpecTodoViewModel>();

        // Go to Symbol in File - same "reachable from anywhere
        // via a global key binding" reason as the two singletons above.
        services.AddSingleton<SymbolQuickPickViewModel>();
        services.AddTransient<IApplyOrchestrationService, ApplyOrchestrationService>();

        // Core Services
        services.AddSingleton<IFileService, FileService>();
        services.AddSingleton<ISpecFileService, SpecFileService>();

        // One watcher per consumer: SpecTodoViewModel takes a factory so the watcher's lifetime is
        // its own, not the container's.
        services.AddTransient<ISpecFileWatcher, SpecFileWatcher>();
        services.AddSingleton<Func<ISpecFileWatcher>>(sp => sp.GetRequiredService<ISpecFileWatcher>);
        services.AddTransient<ISpecFolderWatcher, SpecFolderWatcher>();
        services.AddSingleton<Func<ISpecFolderWatcher>>(sp => sp.GetRequiredService<ISpecFolderWatcher>);

        // ViewModels
        services.AddTransient<CodeReviewSettingsViewModel>();
        services.AddTransient<SettingsViewModel>();
        // AddSingleton rather than AddTransient - the Assistant panel must be
        // reachable from HistoryViewModel's Fork/Rerun without depending on the Explorer page ever
        // having been constructed, and a second accidental instance would mean "Fork" from
        // History silently updates a PromptViewModel/TutorialViewModel nobody is looking at.
        services.AddSingleton<AssistantPanelViewModel>();
        services.AddSingleton<TutorialViewModel>();
        services.AddTransient<HistoryViewModel>();
        // specs/code-mode T5 (R5.10): the tree's badges and the open files' gutters follow the active
        // mode's results, and the open files listen to both sessions' reviews.
        services.AddSingleton<IActivePromptResults, ActivePromptResults>();
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<ExplorerTreeViewModel>(sp,
            (IPromptResultStore)sp.GetRequiredService<IActivePromptResults>()));
        // specs/tool-window-shell T21: the open files, shown as centre tabs.
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<OpenFilesViewModel>(sp,
            (IPromptResultStore)sp.GetRequiredService<IActivePromptResults>(),
            (IEnumerable<TutorialViewModel>)[sp.GetRequiredService<AgentSessions>().Code.Review]));
        services.AddTransient<ExplorerViewModel>();
        services.AddSingleton<PromptViewModel>();

        // The flow's Project step page - AddTransient like
        // every other page-scoped view model above, since it isn't reachable from outside
        // navigation the way AssistantPanelViewModel/TutorialViewModel are.
        // Singleton: it is the flow's Project step and listens to the coordinator.
        services.AddSingleton<MainViewModel>();

        // Epic 35: the guided flow. The coordinator, rail, footer and the Test/Git pages are
        // singletons so the flow's state (step, run number, check results) survives navigation.
        services.AddSingleton<IGitCli, GitCli>();
        services.AddSingleton<IGitService, GitService>();
        services.AddSingleton<IIdMentionIndex, IdMentionIndex>();
        services.AddSingleton<IFlowSpecSource>(sp => sp.GetRequiredService<SpecTodoViewModel>());
        services.AddSingleton<IFlowUndoService, FlowUndoService>();
        services.AddSingleton<ISpecStepNavigator>(sp => new SpecStepNavigator(sp.GetRequiredService<IFlowCoordinator>(), () => sp.GetService<IWorkbenchDocuments>()));

        // specs/ease-of-use R1: the Ready to go card's probes, and the agent gate built on them.
        services.AddSingleton<IReadinessProbe>(sp => new AgentProbe(sp.GetRequiredService<IBuildTestRunner>()));
        services.AddSingleton<IReadinessProbe>(sp => new SignedInProbe(sp.GetRequiredService<IBuildTestRunner>()));
        services.AddSingleton<IReadinessProbe>(sp => new GitProbe(sp.GetRequiredService<IBuildTestRunner>()));
        services.AddSingleton<IReadinessProbe, ChecksProbe>();
        services.AddSingleton<ReadinessViewModel>();
        services.AddSingleton<IAgentGate>(sp => sp.GetRequiredService<ReadinessViewModel>());
        services.AddSingleton<IPromptLauncher>(sp => sp.GetRequiredService<PromptViewModel>());
        services.AddSingleton<IFlowPageAdapterFactory, FlowPageAdapterFactory>();

        // specs/code-mode T3: Spec | Code, remembered per project folder. FlowCoordinator loads it
        // whenever the project folder changes.
        services.AddSingleton<IWorkModeService, WorkModeService>();
        services.AddSingleton<FlowCoordinator>();
        services.AddSingleton<IFlowCoordinator>(sp => sp.GetRequiredService<FlowCoordinator>());
        services.AddSingleton<FlowRailViewModel>();
        services.AddSingleton<HowItWorksViewModel>();
        services.AddSingleton<FlowFooterViewModel>();
        services.AddSingleton<FlowGuideViewModel>();
        services.AddSingleton<TestViewModel>();
        services.AddSingleton<GitViewModel>();
        services.AddSingleton<IQuickRunAgent, PromptQuickRunAgent>();
        services.AddSingleton<QuickRunViewModel>();
        services.AddSingleton<TraceViewModel>();

        // specs/spec-closed-loop T25: the Test step's Verify card and its agent run.
        services.AddSingleton<IVerifyAgent, LlmVerifyAgent>();
        services.AddSingleton<VerifySpecViewModel>();
        services.AddSingleton<SpecStepViewModel>();
        services.AddSingleton<CodeReviewViewModel>();
        services.AddSingleton<BuildStepViewModel>();

        // specs/code-mode T4: one agent session per work mode. The Spec session is the singletons
        // above; the Code session has its own result store (R5.8, R5.9).
        services.AddSingleton<AgentSessionFactory>();
        services.AddSingleton<AgentSessions>();

        // specs/tool-window-shell: the workbench shell's model. IWorkbenchDocuments is mapped
        // by a front end that hosts tools pages as tabs (Avalonia); without it the Tools menu
        // navigates the frame as before (WinUI until that spec's T23).
        services.AddSingleton<IRecentProjects, RecentProjectsService>();
        services.AddSingleton(sp => new WorkbenchLayoutViewModel(
            sp.GetRequiredService<ILocalSettingsService>(), sp.GetRequiredService<IUiDispatcher>(), sp));
        services.AddSingleton<WorkbenchDocumentsViewModel>();
        services.AddSingleton<ToolWindowBadges>();
        services.AddSingleton<NavigationHistoryViewModel>();
        services.AddSingleton<MainToolbarViewModel>();
        services.AddSingleton<ManualTaskBarViewModel>();
        services.AddSingleton<CodeStartViewModel>();
        // specs/codemode-autocomplete T1/T2: suggestions for the Code mode editor's "." popup, built from
        // the members the open document already uses. Stateless, so one instance serves every editor.
        services.AddSingleton<ICompletionProvider, DocumentMemberCompletionProvider>();
        // One popup state per editor, so transient; it gets the shared provider above.
        services.AddTransient<CompletionViewModel>();
        services.AddSingleton<ShellShortcutRouter>();
        services.AddSingleton<IFlowTreeSource, SpecTreeSource>();
        services.AddSingleton<IFlowTreeSource, BuildTreeSource>();
        services.AddSingleton<IFlowTreeSource, TestTreeSource>();
        services.AddSingleton<IFlowTreeSource, SaveTreeSource>();
        services.AddSingleton<FlowTreeViewModel>();

        return services;
    }

    // Where every RunSessionStore writes: %AppData%/<ApplicationDataFolder>/Sessions, read from the
    // same LocalSettingsOptions.ApplicationDataFolder LocalSettingsService uses, so a user-configured
    // data folder covers sessions too. Shared by the Spec and Code sessions' stores (code-mode T4).
    internal static string SessionsFolder(IServiceProvider sp)
    {
        var options = sp.GetRequiredService<IOptions<LocalSettingsOptions>>().Value;
        return Path.Combine(ApplicationDataPaths.Resolve(options.ApplicationDataFolder), "Sessions");
    }
}

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Models;

// specs/code-mode T4 (R5.8): one agent conversation - what the user types, the live output, the last
// result and its proposals, and the review gate over them. AgentSessions holds one per work mode, so a
// run in one mode never lands in the other's store (R5.9).
public sealed record AgentSession(
    WorkMode Mode,
    PromptViewModel Prompt,
    TutorialViewModel Review,
    CodeReviewViewModel CodeReview,
    IPromptResultStore Results,
    AgentChatLog? Chat = null); // T17: the Code session's prompts and changed files; null for Spec.

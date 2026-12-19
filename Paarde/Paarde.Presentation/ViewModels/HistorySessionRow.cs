using Paarde.Presentation.Strings;
using Paarde.Core.Models;

namespace Paarde.Presentation.ViewModels;

// Display wrapper around a persisted RunSession for the History page's master list.
// Pre-formats DisplayText in C# (From), following TutorialViewModel.FormatHistoryEntry's precedent,
// rather than using XAML StringFormat (unused elsewhere in this codebase) or putting UI-specific
// formatting (truncation, locale-dependent date formatting) on the Core RunSession model itself.
public record HistorySessionRow(RunSession Session, string DisplayText)
{
    private const int PromptExcerptMaxLength = 60;

    public static HistorySessionRow From(RunSession session)
    {
        var timestamp = session.StartedAt.ToLocalTime().ToString("g");
        // specs/sdd-workflow R4.4: a spec draft isn't a code change, so it's labelled as one.
        // specs/spec-closed-loop R4.4: so is a Verify run.
        var displayText = session.Kind switch
        {
            RunKind.SpecDraft => string.Format("History_SpecDraftRow".Resolve(), timestamp, Excerpt(session.UserPromptText)),
            RunKind.Verify => string.Format("History_VerifyRow".Resolve(), timestamp, Excerpt(session.UserPromptText)),
            _ => string.Format("History_SessionRow".Resolve(), timestamp, Excerpt(session.UserPromptText), session.FileCount),
        };

        // specs/enforced-code-review R7.2: one line on how the change was reviewed.
        if (session.Review is { } review)
        {
            displayText += " · " + review.Summary();
        }

        return new HistorySessionRow(session, displayText);
    }

    // specs/code-mode T15 (R5.7): a Code-mode run carries a "Code" chip in the list.
    public bool IsCodeMode => Session.Mode == WorkMode.Code;

    private static string Excerpt(string userPromptText)
    {
        var singleLine = userPromptText.ReplaceLineEndings(" ").Trim();

        return singleLine.Length > PromptExcerptMaxLength
            ? singleLine[..PromptExcerptMaxLength] + "…"
            : singleLine;
    }
}

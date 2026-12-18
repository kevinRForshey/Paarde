namespace Paarde.Core.SpecImport;

/// <summary>
/// The in-memory result of fetching, extracting and converting a page, before anything is written
/// to disk (specs/online-spec-to-md R3.1). The preview and the save both compose the final
/// requirements.md from it.
/// </summary>
/// <param name="SourceUrl">The address the page was imported from (R3.10).</param>
/// <param name="PageTitle">The page's title, shown in the preview and the source line.</param>
/// <param name="SuggestedName">The kebab-case spec name suggested from the title (R4.1, R4.2).</param>
/// <param name="Body">The converted Markdown body, without the spec heading or source line.</param>
/// <param name="LeftOutCount">How many elements were replaced with a left-out note (R3.11).</param>
public sealed record ImportedSpecDraft(
    Uri SourceUrl, string PageTitle, string SuggestedName, string Body, int LeftOutCount);

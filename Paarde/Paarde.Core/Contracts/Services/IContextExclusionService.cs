namespace Paarde.Core.Contracts.Services;

// specs/token-optimization R4: keeps build output and dependency folders out of Claude's context by
// adding Read deny rules to the project's .claude/settings.local.json. Claude Code applies Read
// rules to its Read, Grep and Glob tools, so a search no longer wades through obj/ or node_modules/.
public interface IContextExclusionService
{
    // The rules that fit a project, from IProjectTypeDetector's language keys.
    IReadOnlyList<string> RulesFor(IEnumerable<string> languages);

    // Adds whichever of rules aren't there yet and returns exactly those, so removing them later
    // never touches a rule the user wrote. Keeps every other setting in the file.
    Task<IReadOnlyList<string>> AddAsync(string projectPath, IReadOnlyList<string> rules);

    // Removes these rules (and nothing else). A missing file or folder is a no-op.
    Task RemoveAsync(string projectPath, IReadOnlyList<string> rules);
}

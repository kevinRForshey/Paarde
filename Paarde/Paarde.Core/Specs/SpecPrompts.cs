using System.Text;

namespace Paarde.Core.Specs;

// specs/sdd-workflow R4.1, R4.3: the prompts that ask the agent to draft or revise one phase
// document. Each asks for exactly one file at a given path, shows the template (SpecTemplates) so
// drafts and hand-written specs share a shape, and includes the earlier phases' documents in full
// up to MaxUpstreamChars each.
public static class SpecPrompts
{
    // 60 KB per upstream document; beyond that it's cut with a marker saying so.
    public const int MaxUpstreamChars = 60 * 1024;

    public static string Requirements(string specName, string description, string relativePath) =>
        Draft(SpecPhase.Requirements, specName, relativePath, $"""
            Feature, as described by the user:
            {Trimmed(description, "(no description given: infer the feature from the spec name)")}
            """);

    public static string Design(string specName, string requirementsText, string relativePath) =>
        Draft(SpecPhase.Design, specName, relativePath, Upstream("requirements.md", requirementsText));

    public static string Tasks(string specName, string? requirementsText, string? designText, string relativePath)
    {
        var context = new StringBuilder();
        if (requirementsText is not null)
        {
            context.AppendLine(Upstream("requirements.md", requirementsText)).AppendLine();
        }

        if (designText is not null)
        {
            context.AppendLine(Upstream("design.md", designText));
        }

        return Draft(SpecPhase.Tasks, specName, relativePath, context.ToString().TrimEnd());
    }

    // A quick spec (R2.9): just a task list, straight from the user's description.
    public static string QuickTasks(string description, string relativePath) =>
        $"""
        Write a spec for the feature described below, as one new Markdown file at {relativePath}.
        Don't change any other file.

        Format:
        - Start with "# " and a short feature name, then one paragraph saying what the feature does and why.
        - Then a "## Tasks" section: 4 to 12 small, testable checklist items written as "- [ ] ...".
          Put sub-items under an item, indented two spaces, only where they help.
        - Each item should be something an agent can build and a test can check.

        Feature:
        {description.Trim()}
        """;

    // specs/quick-run R7.3: the Quick run's plan. Same format, but as few tasks as the change needs;
    // a plan over maxTasks goes to the Spec step for review, so it mustn't be squeezed under it.
    public static string QuickRunTasks(string description, string relativePath, int maxTasks) =>
        $"""
        Write a short plan for the change described below, as one new Markdown file at {relativePath}.
        Don't change any other file.

        Format:
        - Start with "# " and a short name for the change, then one sentence saying what it does.
        - Then a "## Tasks" section of checklist items written as "- [ ] ...". Use as few items as the
          change needs; a small change is often one or two. Each item should be something an agent can
          build and a test can check.
        - If the change really needs more than {maxTasks} items, list them all. Don't merge unrelated work
          to keep the list short.

        Change:
        {description.Trim()}
        """;

    // R4.3: rewrite the current document following a short instruction, keeping what it doesn't ask
    // to change. upstream holds the earlier phases' documents (file name → text).
    public static string Revise(
        SpecPhase phase,
        string specName,
        string currentText,
        string instruction,
        IReadOnlyList<(string FileName, string Text)> upstream,
        string relativePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Revise the {Noun(phase)} for \"{specName}\" in {relativePath}.");
        sb.AppendLine("Write the whole revised document to that one file. Don't change any other file.");
        sb.AppendLine("Change only what the instruction asks for, keep everything else as it is, and keep the existing");
        sb.AppendLine("numbering (R1, R1.1, …) unless the instruction says otherwise. New items get new numbers.");
        sb.AppendLine();
        sb.AppendLine("Instruction:");
        sb.AppendLine(instruction.Trim());
        sb.AppendLine();
        sb.AppendLine(Upstream(Path.GetFileName(relativePath), currentText, "The current document"));
        foreach (var (fileName, text) in upstream)
        {
            sb.AppendLine();
            sb.AppendLine(Upstream(fileName, text));
        }

        sb.AppendLine();
        sb.Append(Rules(phase));
        return sb.ToString().TrimEnd();
    }

    // The upstream documents a phase's draft or revision is based on.
    public static IReadOnlyList<(string FileName, string Text)> UpstreamFor(SpecPhase phase, string? requirementsText, string? designText)
    {
        var list = new List<(string, string)>();
        if (phase > SpecPhase.Requirements && requirementsText is not null)
        {
            list.Add(("requirements.md", requirementsText));
        }

        if (phase > SpecPhase.Design && designText is not null)
        {
            list.Add(("design.md", designText));
        }

        return list;
    }

    // Cuts text longer than MaxUpstreamChars, saying how much was left out.
    public static string Truncate(string text, string fileName)
    {
        if (text.Length <= MaxUpstreamChars)
        {
            return text;
        }

        var omitted = text.Length - MaxUpstreamChars;
        return text[..MaxUpstreamChars] + $"\n\n[… {fileName} is cut here: {omitted:N0} more characters aren't included.]";
    }

    private static string Draft(SpecPhase phase, string specName, string relativePath, string context)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Write the {Noun(phase)} for \"{specName}\" as one new Markdown file at {relativePath}.");
        sb.AppendLine("Don't change any other file, and don't write code: this is the spec, not the implementation.");
        sb.AppendLine();
        sb.AppendLine(context);
        sb.AppendLine();
        sb.Append(Rules(phase));
        return sb.ToString().TrimEnd();
    }

    private static string Rules(SpecPhase phase)
    {
        var sb = new StringBuilder();
        sb.AppendLine("What a good document looks like:");
        sb.AppendLine(phase switch
        {
            SpecPhase.Requirements => """
                - Say what the feature must do and why, not how. No implementation details.
                - Number every requirement: groups "### R1 — Name", then one testable statement per item,
                  written as "- **R1.1** ...". Every statement should be something a test could check.
                - Include acceptance criteria (AC-1, AC-2, …), non-goals, and open questions (or "None").
                """,
            SpecPhase.Design => """
                - Explain how the approved requirements will be met: approach, the components to add or
                  change, data and interfaces, error handling, testing, and risks.
                - Mention requirement IDs (R1.1) where a part of the design serves them.
                - Be concrete enough that the tasks follow from it, but don't paste whole implementations.
                """,
            _ => """
                - A GitHub checklist of small tasks in build order, written as "- [ ] ...", grouped under
                  "## " headings where that helps. Sub-tasks are indented two spaces.
                - Each task is something an agent can build in one go and a test can check.
                - End every task with the requirements it covers, like _(R1.2, R3)_. Use only IDs that
                  exist in the requirements, and make sure every requirement is covered by some task.
                - Include explicit test tasks where they make sense.
                """,
        });
        sb.AppendLine();
        sb.AppendLine("Use this template's headings (the HTML comments are hints; leave them out of your document):");
        sb.AppendLine();
        sb.AppendLine("```markdown");
        sb.AppendLine(SpecTemplates.For(phase, "{name}").TrimEnd());
        sb.AppendLine("```");
        return sb.ToString();
    }

    private static string Upstream(string fileName, string text, string? label = null) =>
        $"""
        {label ?? "The approved " + fileName}:

        ````markdown
        {Truncate(text.TrimEnd(), fileName)}
        ````
        """;

    private static string Trimmed(string text, string whenEmpty) =>
        string.IsNullOrWhiteSpace(text) ? whenEmpty : text.Trim();

    private static string Noun(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => "requirements",
        SpecPhase.Design => "design",
        _ => "task list",
    };
}

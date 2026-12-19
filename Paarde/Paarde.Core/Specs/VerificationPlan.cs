namespace Paarde.Core.Specs;

// specs/spec-closed-loop R4.2: how an item's evidence was found, strongest first in precedence order
// (R4.6): the user's verdict, then Tested, then the agent's verdict.
public enum EvidenceKind
{
    None,
    Tested,
    AgentMet,
    AgentNotMet,
    SignedOff,
    UserNotMet,
}

public enum AgentStatus
{
    Met,
    NotMet,
    Unsure,
}

// R4.4: one item's agent judgement, with a one-sentence reason and "path:line" references.
public sealed record AgentVerdict(string Id, AgentStatus Status, string Reason, IReadOnlyList<string> References);

// R4.6: the user's sign-off (Met) or Not met, with an optional note.
public sealed record UserVerdict(string Id, bool Met, string? Note);

// One row of the Verify card. Detail explains the evidence (a reason, a note, or why tests don't
// count yet); References are "path:line" locations.
public sealed record VerificationItem(string Id, string Text, EvidenceKind Evidence, string? Detail, IReadOnlyList<string> References)
{
    // Not met, or no evidence: what Close spec waits for (R4.7).
    public bool IsOpen => Evidence is EvidenceKind.None or EvidenceKind.AgentNotMet or EvidenceKind.UserNotMet;
}

// specs/spec-closed-loop R4.2, R4.6, R4.7, R4.10: the Verify card's items and their evidence. Pure.
public static class VerificationPlan
{
    // AC-10: the item a spec with neither leaf requirements nor acceptance criteria verifies as a whole.
    public const string SpecItemId = "Spec";
    public const string SpecItemText = "The spec as a whole";

    // Every leaf requirement and every AC- ID, in document order; a single Spec item when there are
    // none. `mentions` is the project scan (all IDs, not just the trace rows', so AC- items can be
    // Tested too). Works with an empty trace and no mentions (R4.10): items then start at None.
    public static IReadOnlyList<VerificationItem> Build(
        RequirementIndex index,
        SpecTrace trace,
        IReadOnlyList<IdMention> mentions,
        CheckRunSummary? lastChecks,
        IReadOnlyDictionary<string, AgentVerdict> agent,
        IReadOnlyDictionary<string, UserVerdict> user)
    {
        var leaves = new HashSet<string>(index.Leaves, StringComparer.OrdinalIgnoreCase);
        var ids = index.Ids
            .Where(id => leaves.Contains(id) || id.StartsWith("AC-", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var newestChange = trace.Rows.ToDictionary(
            r => r.Id,
            r => r.Files.Count == 0 ? (DateTimeOffset?)null : r.Files.Max(f => f.LastAt),
            StringComparer.OrdinalIgnoreCase);

        if (ids.Count == 0)
        {
            return [Item(SpecItemId, SpecItemText, [], null, lastChecks, agent, user)];
        }

        return [.. ids.Select(id => Item(
            id,
            index.TextOf(id),
            TestMentionsOf(id, mentions),
            newestChange.GetValueOrDefault(id),
            lastChecks,
            agent,
            user))];
    }

    // R4.7: why Close spec (or Close with exceptions) is disabled, or null when it may close. With
    // exceptions, every open item needs a note: from `exceptionNotes`, or the user's own Not met note.
    public static string? CloseBlockedReason(
        IReadOnlyList<VerificationItem> items,
        bool withExceptions,
        IReadOnlyDictionary<string, string>? exceptionNotes = null)
    {
        var open = items.Where(i => i.IsOpen).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        if (!withExceptions)
        {
            return open.Count == 1
                ? $"{open[0].Id} isn't verified yet."
                : $"{open.Count} items aren't verified yet: {List(open)}.";
        }

        var unnoted = open.Where(i => !HasNote(i, exceptionNotes)).ToList();
        return unnoted.Count == 0 ? null : $"Add a note to each exception: {List(unnoted)}.";
    }

    private static bool HasNote(VerificationItem item, IReadOnlyDictionary<string, string>? notes) =>
        notes is not null && notes.TryGetValue(item.Id, out var note) && !string.IsNullOrWhiteSpace(note) ||
        item.Evidence == EvidenceKind.UserNotMet && !string.IsNullOrWhiteSpace(item.Detail);

    private static string List(IReadOnlyList<VerificationItem> items)
    {
        const int Shown = 5;
        var ids = string.Join(", ", items.Take(Shown).Select(i => i.Id));
        return items.Count > Shown ? $"{ids} and {items.Count - Shown} more" : ids;
    }

    // Test mentions of the item itself or of a deeper ID under it (R1.2's test also tests R1).
    private static List<IdMention> TestMentionsOf(string id, IReadOnlyList<IdMention> mentions) =>
        [.. mentions.Where(m => m.IsTest && RequirementIndex.SelfAndAncestors(m.Id).Contains(id, StringComparer.OrdinalIgnoreCase))];

    private static VerificationItem Item(
        string id,
        string text,
        IReadOnlyList<IdMention> tests,
        DateTimeOffset? newestChange,
        CheckRunSummary? lastChecks,
        IReadOnlyDictionary<string, AgentVerdict> agent,
        IReadOnlyDictionary<string, UserVerdict> user)
    {
        if (user.TryGetValue(id, out var mine))
        {
            return new VerificationItem(id, text, mine.Met ? EvidenceKind.SignedOff : EvidenceKind.UserNotMet, Blank(mine.Note), []);
        }

        var testRefs = tests.Select(m => $"{m.Path}:{m.Line}").Distinct(StringComparer.Ordinal).ToList();
        string? whyNotTested = null;
        if (tests.Count > 0)
        {
            // R4.2, R4.3: the checks as a whole passed after the item's code last changed. With no
            // trace entries a passing run is enough.
            if (lastChecks is null)
            {
                whyNotTested = "Tests mention it, but the checks haven't run yet.";
            }
            else if (!lastChecks.Passed)
            {
                whyNotTested = "Tests mention it, but the last check run didn't pass.";
            }
            else if (newestChange is { } changed && lastChecks.At <= changed)
            {
                whyNotTested = "Tests mention it, but its code changed after the last check run.";
            }
            else
            {
                var count = testRefs.Count == 1 ? "1 test location" : $"{testRefs.Count} test locations";
                return new VerificationItem(id, text, EvidenceKind.Tested, $"Mentioned in {count}; the last check run passed.", testRefs);
            }
        }

        if (agent.TryGetValue(id, out var verdict))
        {
            switch (verdict.Status)
            {
                case AgentStatus.Met:
                    return new VerificationItem(id, text, EvidenceKind.AgentMet, Blank(verdict.Reason), verdict.References);
                case AgentStatus.NotMet:
                    return new VerificationItem(id, text, EvidenceKind.AgentNotMet, Blank(verdict.Reason), verdict.References);
                case AgentStatus.Unsure:
                    // R4.4: unsure counts as no evidence, but the reason still helps.
                    return new VerificationItem(id, text, EvidenceKind.None, $"The agent is unsure: {verdict.Reason}".TrimEnd(' ', ':'), verdict.References);
            }
        }

        return new VerificationItem(id, text, EvidenceKind.None, whyNotTested, testRefs);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

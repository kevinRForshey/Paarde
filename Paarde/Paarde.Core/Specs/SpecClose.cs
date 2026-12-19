using System.Globalization;
using System.Text;

namespace Paarde.Core.Specs;

// Everything a close writes down. ExceptionNotes holds the note for each item closed open.
public sealed record VerificationRecord(
    string SpecName,
    DateTimeOffset ClosedAt,
    SpecVerdict Verdict,
    IReadOnlyList<VerificationItem> Items,
    IReadOnlyDictionary<string, string> ExceptionNotes,
    CheckRunSummary? LastChecks,
    string? AgentRunId);

// specs/spec-closed-loop R4.8, NFR-4: verification.md. Deterministic for the same record (UTC times,
// '\n' line endings), so a re-close with nothing new doesn't show up as a diff.
public static class VerificationMarkdown
{
    public const string FileName = "verification.md";

    public static string Render(VerificationRecord record)
    {
        var sb = new StringBuilder();
        sb.Append("# Verification — ").Append(record.SpecName).Append("\n\n");
        sb.Append("- **Verdict:** ").Append(VerdictText(record.Verdict)).Append('\n');
        sb.Append("- **Closed:** ").Append(Time(record.ClosedAt)).Append('\n');
        sb.Append("- **Checks:** ").Append(record.LastChecks is { } checks
            ? $"{checks.PassedCount} of {checks.Total} passed, {Time(checks.At)}"
            : "not run").Append('\n');
        if (!string.IsNullOrWhiteSpace(record.AgentRunId))
        {
            sb.Append("- **Agent run:** ").Append(record.AgentRunId).Append('\n');
        }

        sb.Append("\n| ID | Item | Evidence | Detail |\n|---|---|---|---|\n");
        foreach (var item in record.Items)
        {
            var detail = item.Detail ?? string.Empty;
            if (item.References.Count > 0)
            {
                detail = (detail + " (" + string.Join(", ", item.References) + ")").Trim();
            }

            if (item.IsOpen && record.ExceptionNotes.TryGetValue(item.Id, out var note) && !string.IsNullOrWhiteSpace(note))
            {
                detail = (detail + " Exception: " + note.Trim()).Trim();
            }

            sb.Append("| ").Append(Cell(item.Id))
              .Append(" | ").Append(Cell(item.Text))
              .Append(" | ").Append(EvidenceText(item.Evidence))
              .Append(" | ").Append(Cell(detail))
              .Append(" |\n");
        }

        if (record.Items.Any(i => i.Evidence == EvidenceKind.Tested))
        {
            // R4.3: Tested isn't a per-test result.
            sb.Append("\n_Tested is based on the last check run passing as a whole, after the item's last traced change._\n");
        }

        return sb.ToString();
    }

    public static string VerdictText(SpecVerdict verdict) => verdict == SpecVerdict.Done ? "Done ✓" : "Done with exceptions";

    public static string EvidenceText(EvidenceKind evidence) => evidence switch
    {
        EvidenceKind.Tested => "Tested",
        EvidenceKind.AgentMet => "Agent checked",
        EvidenceKind.AgentNotMet => "Not met (agent)",
        EvidenceKind.SignedOff => "Signed off",
        EvidenceKind.UserNotMet => "Not met",
        _ => "No evidence",
    };

    private static string Time(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Cell(string text) => text.ReplaceLineEndings(" ").Replace("|", "\\|", StringComparison.Ordinal).Trim();
}

// specs/spec-closed-loop R4.6, R4.7: writes a close (verification.md and spec.json's verification
// block) and keeps the user's verdicts in spec.json as they're made.
public static class SpecCloseService
{
    public static void Close(SpecFolder spec, SpecStatus status, VerificationRecord record, Func<string, string?>? readFile = null)
    {
        var folder = spec.FolderPath ?? throw new InvalidOperationException("Only a spec folder can be closed.");
        readFile ??= SpecGate.ReadFileOrNull;
        var hash = SpecGate.VerifiedDocumentHash(readFile(spec.RequirementsPath), readFile(spec.TasksPath))
            ?? throw new InvalidOperationException("The spec has no requirements or tasks to verify.");

        var verification = status.Verification ??= new SpecVerification();
        verification.ClosedAt = record.ClosedAt;
        verification.Verdict = record.Verdict;
        verification.RequirementsSha256 = hash;
        var open = record.Items.Where(i => i.IsOpen).Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var notes = record.ExceptionNotes
            .Where(p => open.Contains(p.Key) && !string.IsNullOrWhiteSpace(p.Value))
            .ToDictionary(p => p.Key, p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        verification.Exceptions = notes.Count == 0 ? null : notes;

        WriteText(Path.Combine(folder, VerificationMarkdown.FileName), VerificationMarkdown.Render(record));
        SpecStatusFile.Write(folder, status);
    }

    // R4.6: records (or, with null, clears) the user's verdict on one item and saves spec.json.
    public static void SetUserVerdict(SpecFolder spec, SpecStatus status, string id, UserVerdict? verdict)
    {
        var folder = spec.FolderPath ?? throw new InvalidOperationException("Only a spec folder keeps verdicts.");
        var verification = status.Verification ??= new SpecVerification();
        var verdicts = verification.UserVerdicts ??= new Dictionary<string, StoredUserVerdict>(StringComparer.OrdinalIgnoreCase);
        if (verdict is null)
        {
            verdicts.Remove(id);
        }
        else
        {
            verdicts[id] = new StoredUserVerdict(verdict.Met, string.IsNullOrWhiteSpace(verdict.Note) ? null : verdict.Note.Trim());
        }

        if (verdicts.Count == 0)
        {
            verification.UserVerdicts = null;
        }

        SpecStatusFile.Write(folder, status);
    }

    private static void WriteText(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }
}

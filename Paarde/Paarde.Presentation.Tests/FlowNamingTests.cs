using System.Text.RegularExpressions;
using Paarde.Core.Flow;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests;

// specs/usability-improvement T1.1 (R6.1, R6.2, R6.3): every flow step has one name, taken from
// FlowNames, and no user-visible text shows code. Scans the same places as StaleWordingTests (the
// text-bearing XAML attributes of both shells, and the string literals in Strings/Resources.cs and
// the view models) for a FlowStep code name used as a step name, an exception type name or a dotted
// code identifier. Text assigned to a Details property is exempt (R6.3), and so are log messages.
// No string-matching test needed an automation id for this: none looks up the renamed texts.
public partial class FlowNamingTests
{
    private static readonly FlowStep[] Steps = [FlowStep.Folder, FlowStep.Spec, FlowStep.Implement, FlowStep.Test, FlowStep.Git];

    // A code name on its own (a nav or tab label), followed by "step" or "page", or as where to go.
    // "Git keeps a history…" and "Choose Folder…" use the word, not the step, so they pass.
    [GeneratedRegex(@"^(?:Folder|Implement|Git)$|\b(?:Folder|Implement|Git)\s+(?:step|page)\b|(?:\b(?:Continue|Go|Back|Move|Return|Skip)\s+to|←|→)\s+(?:the\s+)?(?:Folder|Implement|Git)\b")]
    private static partial Regex CodeStepName();

    [GeneratedRegex(@"\b\w+Exception\b")]
    private static partial Regex ExceptionTypeName();

    // Headroom.RouteAllPrompts, FlowStep.Git. File names such as tasks.md are fine.
    [GeneratedRegex(@"\b[A-Za-z_]\w*(?:\.[A-Z]\w*)+\b")]
    private static partial Regex DottedIdentifier();

    [GeneratedRegex(@"\b(?:Text|Content|Header|ToolTip\.Tip|ToolTipService\.ToolTip|AutomationProperties\.Name|Message|Title|Watermark|PlaceholderText|Description)=""([^""{]*)""")]
    private static partial Regex TextAttribute();

    // R6.3: raw text may appear inside a Details section; log messages never reach the UI.
    [GeneratedRegex(@"\w*Details\w*\s*=[^=>]|\bLog(?:Trace|Debug|Information|Warning|Error|Critical)\(")]
    private static partial Regex ExemptLine();

    [Fact]
    public void FlowNames_GiveEachStepOneName()
    {
        Assert.Equal("Project, Spec, Build, Test, Save", string.Join(", ", FlowNames.Steps));
        Assert.Equal(string.Join(", ", FlowNames.Steps), string.Join(", ", Steps.Select(FlowNames.Step)));
        Assert.All(Steps, step => Assert.Equal(FlowNames.Step(step), FlowCoordinator.DisplayName(step)));
        Assert.All(Steps, step => Assert.DoesNotMatch(CodeStepName(), FlowNames.Step(step)));
    }

    [Fact]
    public void HowPaardeWorks_NamesTheStepsFromFlowNames() =>
        Assert.Equal(
            string.Join(", ", FlowNames.Steps),
            string.Join(", ", FlowGuidance.HowItWorks.Where(line => !line.IsPhase).Select(line => line.Title)));

    [Fact]
    public void ViewsAndStrings_NameStepsOnlyByFlowNames() =>
        Assert.Empty(Scan(CodeStepName().IsMatch, CodeStepName().IsMatch));

    [Fact]
    public void ViewsAndStrings_ShowNoExceptionTypesOrCodeIdentifiers() =>
        Assert.Empty(Scan(
            text => ExceptionTypeName().IsMatch(text) || DottedIdentifier().IsMatch(text),
            ShowsCode));

    [Theory]
    [InlineData("Continue to Git", true)]
    [InlineData("They're on the Git step if you want to keep them.", true)]
    [InlineData("Git", true)]
    [InlineData("← Implement", true)]
    [InlineData("Back to the Folder step", true)]
    [InlineData("Continue to Save", false)]
    [InlineData("Git keeps a history of your work.", false)]
    [InlineData("Choose Folder…", false)]
    [InlineData("Implement the next task", false)]
    public void TheStepNameCheck_CatchesCodeNames(string text, bool hit) =>
        Assert.Equal(hit, CodeStepName().IsMatch(text));

    [Theory]
    [InlineData("Couldn't read the specs: IOException", true)]
    [InlineData("Turn on Headroom.RouteAllPrompts first.", true)]
    [InlineData("Moved back to FlowStep.Implement.", true)]
    [InlineData("Couldn't save {Path.GetFileName(path)}: {ex.Message}", false)]
    [InlineData("Wrote .paarde/review.json. Commit it to share it.", false)]
    [InlineData("Approve tasks.md, then build.", false)]
    [InlineData("No task yet for: {string.Join(\", \", report.Uncovered)}.", false)]
    [InlineData("Skipped {string.Join(\", \", files.Select(f => f.Path))} in Paarde.Core.", true)]
    public void TheCodeTextCheck_CatchesExceptionsAndIdentifiers(string literal, bool hit) =>
        Assert.Equal(hit, ShowsCode(Assert.Single(SourceLiterals("x = $\"" + literal + "\";"))));

    [Fact]
    public void TheLiteralScanner_ReadsOnlyTheTextAroundHoles() =>
        Assert.Equal(
            ["a {b} ", "c", "d", "e"],
            SourceLiterals("""F($"a {{b}} {string.Join(", ", x)}", "c", 'q', @"v.W", "d") + "e" // "f" """));

    // C# literals include settings keys and file names, so a dotted identifier only counts inside a
    // sentence (text with a space in it).
    private static bool ShowsCode(string text) =>
        ExceptionTypeName().IsMatch(text) || (text.Contains(' ') && DottedIdentifier().IsMatch(text));

    private static List<string> Scan(Func<string, bool> xamlRule, Func<string, bool> sourceRule)
    {
        var root = StaleWordingTests.FindRepoRoot();
        var hits = new List<string>();

        var xaml = StaleWordingTests.Files(root, "Paarde.Avalonia", "*.axaml")
            .Concat(StaleWordingTests.Files(root, "Paarde.WinUI", "*.xaml"));
        foreach (var file in xaml)
        {
            ScanFile(file, line => TextAttribute().Matches(line).Select(m => m.Groups[1].Value), xamlRule, hits, skip: null);
        }

        var sources = new[] { Path.Combine(root, "Paarde.Presentation", "Strings", "Resources.cs") }
            .Concat(StaleWordingTests.Files(root, Path.Combine("Paarde.Presentation", "ViewModels"), "*.cs"));
        foreach (var file in sources)
        {
            ScanFile(file, SourceLiterals, sourceRule, hits, ExemptLine());
        }

        return hits;
    }

    private static void ScanFile(string file, Func<string, IEnumerable<string>> values, Func<string, bool> rule, List<string> hits, Regex? skip)
    {
        var lineNumber = 0;
        foreach (var line in File.ReadLines(file))
        {
            lineNumber++;
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal) || skip?.IsMatch(line) == true)
            {
                continue;
            }

            foreach (var text in values(line))
            {
                if (rule(text))
                {
                    hits.Add($"{Path.GetFileName(file)}:{lineNumber}: \"{text}\"");
                }
            }
        }
    }

    // The text of each plain or interpolated ($"…") literal on one line, as the user would see it:
    // interpolation holes are code, so they are dropped, and a string inside a hole (string.Join's
    // ", ") is part of the hole. A regex can't see where such a hole ends. Verbatim, raw and char
    // literals and a trailing // comment are skipped.
    internal static List<string> SourceLiterals(string line)
    {
        var texts = new List<string>();
        var i = 0;
        while (i < line.Length)
        {
            var c = line[i];
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
            {
                break;
            }

            if (c == '\'')
            {
                i = SkipQuoted(line, i + 1, '\'');
            }
            else if (c == '@' && i + 1 < line.Length && line[i + 1] == '"' || c == '$' && line.AsSpan(i).StartsWith("$@\"") || c == '@' && line.AsSpan(i).StartsWith("@$\""))
            {
                i = SkipVerbatim(line, line.IndexOf('"', i) + 1);
            }
            else if (line.AsSpan(i).StartsWith("\"\"\"") || line.AsSpan(i).StartsWith("$\"\"\""))
            {
                var end = line.IndexOf("\"\"\"", line.IndexOf('"', i) + 3, StringComparison.Ordinal);
                i = end < 0 ? line.Length : end + 3;
            }
            else if (c == '"' || c == '$' && i + 1 < line.Length && line[i + 1] == '"')
            {
                var interpolated = c == '$';
                var text = new System.Text.StringBuilder();
                i = ReadLiteral(line, interpolated ? i + 2 : i + 1, interpolated, text);
                texts.Add(text.ToString());
            }
            else
            {
                i++;
            }
        }

        return texts;
    }

    // Reads up to the closing quote; returns the index after it.
    private static int ReadLiteral(string line, int i, bool interpolated, System.Text.StringBuilder? text)
    {
        while (i < line.Length)
        {
            var c = line[i];
            if (c == '\\' && i + 1 < line.Length)
            {
                text?.Append(line, i, 2);
                i += 2;
            }
            else if (c == '"')
            {
                return i + 1;
            }
            else if (interpolated && (c == '{' || c == '}') && i + 1 < line.Length && line[i + 1] == c)
            {
                text?.Append(c);
                i += 2;
            }
            else if (interpolated && c == '{')
            {
                i = SkipHole(line, i + 1);
            }
            else
            {
                text?.Append(c);
                i++;
            }
        }

        return i;
    }

    // Skips an interpolation hole, including the literals and braces inside it.
    private static int SkipHole(string line, int i)
    {
        var depth = 1;
        while (i < line.Length && depth > 0)
        {
            var c = line[i];
            if (c == '"' || c == '$' && i + 1 < line.Length && line[i + 1] == '"')
            {
                var interpolated = c == '$';
                i = ReadLiteral(line, interpolated ? i + 2 : i + 1, interpolated, text: null);
                continue;
            }

            if (c == '\'')
            {
                i = SkipQuoted(line, i + 1, '\'');
                continue;
            }

            depth += c == '{' ? 1 : c == '}' ? -1 : 0;
            i++;
        }

        return i;
    }

    private static int SkipQuoted(string line, int i, char quote)
    {
        while (i < line.Length && line[i] != quote)
        {
            i += line[i] == '\\' ? 2 : 1;
        }

        return i + 1;
    }

    private static int SkipVerbatim(string line, int i)
    {
        while (i < line.Length)
        {
            if (line[i] == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return i;
    }
}

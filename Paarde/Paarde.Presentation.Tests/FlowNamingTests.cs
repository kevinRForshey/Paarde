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

    // Plain and interpolated ($"…") literals. Verbatim and char literals are skipped.
    [GeneratedRegex(@"(?<![\w@""'])\$?""((?:[^""\\\n]|\\.)*)""")]
    private static partial Regex StringLiteral();

    // An interpolation hole is code, not text. A hole with a quote inside it cuts the literal short,
    // so an unclosed hole runs to the end.
    [GeneratedRegex(@"\{[^{}]*(?:\}|$)")]
    private static partial Regex InterpolationHole();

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
    public void TheCodeTextCheck_CatchesExceptionsAndIdentifiers(string literal, bool hit) =>
        Assert.Equal(hit, ShowsCode(VisibleText(literal)));

    // C# literals include settings keys and file names, so a dotted identifier only counts inside a
    // sentence (text with a space in it).
    private static bool ShowsCode(string text) =>
        ExceptionTypeName().IsMatch(text) || (text.Contains(' ') && DottedIdentifier().IsMatch(text));

    private static string VisibleText(string literal) => InterpolationHole().Replace(literal, string.Empty);

    private static List<string> Scan(Func<string, bool> xamlRule, Func<string, bool> sourceRule)
    {
        var root = StaleWordingTests.FindRepoRoot();
        var hits = new List<string>();

        var xaml = StaleWordingTests.Files(root, "Paarde.Avalonia", "*.axaml")
            .Concat(StaleWordingTests.Files(root, "Paarde.WinUI", "*.xaml"));
        foreach (var file in xaml)
        {
            ScanFile(file, TextAttribute(), xamlRule, hits, skip: null);
        }

        var sources = new[] { Path.Combine(root, "Paarde.Presentation", "Strings", "Resources.cs") }
            .Concat(StaleWordingTests.Files(root, Path.Combine("Paarde.Presentation", "ViewModels"), "*.cs"));
        foreach (var file in sources)
        {
            ScanFile(file, StringLiteral(), text => sourceRule(VisibleText(text)), hits, ExemptLine());
        }

        return hits;
    }

    private static void ScanFile(string file, Regex values, Func<string, bool> rule, List<string> hits, Regex? skip)
    {
        var lineNumber = 0;
        foreach (var line in File.ReadLines(file))
        {
            lineNumber++;
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal) || skip?.IsMatch(line) == true)
            {
                continue;
            }

            foreach (Match match in values.Matches(line))
            {
                if (rule(match.Groups[1].Value))
                {
                    hits.Add($"{Path.GetFileName(file)}:{lineNumber}: {match.Value}");
                }
            }
        }
    }
}

using System.Diagnostics;
using System.Text;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.SpecTodo;

// specs/spec-todo T5: a port of the SpecToToDoList Rider plugin's SpecEngineTest, plus Paarde-specific
// additions (repo-wide round trip, keys, CanAddChildAsHeading).
public class SpecEngineTests
{
    private const string Example =
        "# Product Spec\n" +
        "\n" +
        "## Epic: Checkout\n" +
        "Some description that is preserved.\n" +
        "\n" +
        "### Feature: Payment\n" +
        "- [x] Task: Integrate gateway\n" +
        "  - [x] Sandbox account\n" +
        "  - [ ] Production keys\n" +
        "- [ ] Bug: Double charge on retry\n" +
        "\n" +
        "### [ ] Feature: Receipts\n";

    private static SpecItem Find(SpecDocument doc, string title) => doc.AllItems().First(i => i.Title == title);

    private static void RoundTrip(string text) => Assert.Equal(text, SpecSerializer.Serialize(SpecParser.Parse(text)));

    // Structural dump: one line per item, indented by depth.
    private static string Outline(SpecDocument doc)
    {
        var sb = new StringBuilder();
        Visit(doc.Root, 0);
        return sb.ToString();

        void Visit(SpecItem item, int depth)
        {
            foreach (var c in item.ChildItems)
            {
                sb.Append(new string(' ', depth * 2)).Append(c.Kind.DisplayName()).Append(':').Append(c.Title);
                if (c.Checked is { } isChecked)
                {
                    sb.Append(isChecked ? " [x]" : " [ ]");
                }

                sb.Append('\n');
                Visit(c, depth + 1);
            }
        }
    }

    private static void ReparsesIdentically(SpecDocument doc)
    {
        var text = SpecSerializer.Serialize(doc);
        Assert.True(Outline(doc) == Outline(SpecParser.Parse(text)), $"model and re-parsed text diverge:\n{text}");
    }

    // ------------------------------------------------------------------ round trip (NFR-2, SF-10..SF-12)

    [Fact]
    public void RoundTripsTheExample() => RoundTrip(Example);

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\n\n")]
    [InlineData("no newline")]
    [InlineData("- [ ] a")]
    [InlineData("- [ ] a\n")]
    [InlineData("# T\r\n\r\n- [x] a\r\n  - [ ] b\r\n")]
    [InlineData("# T\r\n- [ ] a")]
    [InlineData("  -   [X]   spaced   \n\t- [ ] tab\n")]
    [InlineData("1. [ ] one\n2) [x] two\n")]
    [InlineData("```\n- [ ] not an item\n# nor a heading\n```\n- [ ] item\n")]
    [InlineData("~~~~md\n```\n- [ ] still code\n~~~~\n")]
    [InlineData("#NoSpace\n####### seven\n")]
    [InlineData("| a | b |\n|---|---|\n| - [ ] x | y |\n")]
    [InlineData("## [x] Task: done heading\n## [ ]\n## Epic:\n")]
    [InlineData("- [ ]\n- [x]   \n")]
    [InlineData("**Epic:** bold\n- [ ] **Bug** - thing\n")]
    public void RoundTripsOddInputs(string text) => RoundTrip(text);

    // AC-5: every Markdown file in this repository round-trips unchanged, untouched or after a no-op edit pass.
    [Fact]
    public void RoundTripsEveryRepositoryMarkdownFile()
    {
        var root = FindRepoRoot();
        var files = Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git" or "node_modules"))
            .ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var doc = SpecParser.Parse(text);
            Assert.True(text == SpecSerializer.Serialize(doc), $"round trip changed {file}");

            // Setting every checkbox to its current value must not change a byte either. Only leaves:
            // checking a parent sets its children too, so on a parent with mixed children (an open
            // task with a done subtask) it is a real edit, not a no-op.
            var editor = new SpecEditor(doc);
            foreach (var item in doc.AllItems().Where(i => i.HasOwnCheckbox && i.CheckableItems().Count() == 1).ToList())
            {
                editor.SetChecked(item, item.Checked == true);
            }

            Assert.True(text == SpecSerializer.Serialize(doc), $"no-op edit changed {file}");
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Paarde.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (Paarde.slnx) not found.");
    }

    // ------------------------------------------------------------------ parsing (SF-1..SF-11, AC-1)

    [Fact]
    public void ParsesExampleHierarchyAndKinds()
    {
        var doc = SpecParser.Parse(Example);
        Assert.Equal(
            "Section:Product Spec\n" +
            "  Epic:Checkout\n" +
            "    Feature:Payment\n" +
            "      Task:Integrate gateway [x]\n" +
            "        Subtask:Sandbox account [x]\n" +
            "        Subtask:Production keys [ ]\n" +
            "      Bug:Double charge on retry [ ]\n" +
            "    Feature:Receipts [ ]\n",
            Outline(doc));
        Assert.Equal((2, 5), doc.Progress());
        Assert.Equal(SpecItemStatus.Partial, Find(doc, "Payment").Status);
        Assert.Equal(SpecItemStatus.Partial, Find(doc, "Integrate gateway").Status);
        Assert.Equal(SpecItemStatus.Done, Find(doc, "Sandbox account").Status);
        Assert.Equal(SpecItemStatus.Open, Find(doc, "Receipts").Status);
        Assert.Equal(6, Find(doc, "Integrate gateway").SourceLine);
    }

    [Fact]
    public void KindPrefixes()
    {
        var doc = SpecParser.Parse(
            "- [ ] epic: a\n- [ ] **Story:** b\n- [ ] **Chore**: c\n- [ ] Bug - d\n- [ ] Sub-task: e\n- [ ] Tasks: f\n- [ ] Taskforce g\n");
        Assert.Equal(
            [SpecItemKind.Epic, SpecItemKind.Story, SpecItemKind.Chore, SpecItemKind.Bug, SpecItemKind.Subtask, SpecItemKind.Task, SpecItemKind.Task],
            doc.AllItems().Select(i => i.Kind).ToList());
        Assert.Equal(["a", "b", "c", "d", "e", "Tasks: f", "Taskforce g"], doc.AllItems().Select(i => i.Title).ToList());
    }

    [Fact]
    public void CodeFencesHideItems()
    {
        var doc = SpecParser.Parse("```\n- [ ] hidden\n```\n- [ ] shown\n");
        Assert.Equal(["shown"], doc.AllItems().Select(i => i.Title).ToList());
    }

    [Fact]
    public void TextOwnershipFollowsIndentation()
    {
        var doc = SpecParser.Parse("- [ ] a\n  continuation\nparagraph\n");
        Assert.Single(Find(doc, "a").Children);
        Assert.Equal(2, doc.Root.Children.Count);
    }

    [Fact]
    public void HeadingsNestByLevel()
    {
        var doc = SpecParser.Parse("# A\n### B\n## C\n#### D\n# E\n");
        Assert.Equal("Section:A\n  Section:B\n  Section:C\n    Section:D\nSection:E\n", Outline(doc));
        Assert.Null(Find(doc, "A").Checked);
        Assert.Equal(SpecItemStatus.None, Find(doc, "A").Status);
    }

    [Fact]
    public void KeysIdentifyItemsByPathAndOccurrence()
    {
        var doc = SpecParser.Parse("# A\n- [ ] x\n- [ ] x\n# A\n- [ ] x\n");
        var keys = doc.AllItems().Select(i => i.Key).ToList();
        Assert.Equal(
            ["Section:A#0", "Section:A#0/Task:x#0", "Section:A#0/Task:x#1", "Section:A#1", "Section:A#1/Task:x#0"],
            keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    // ------------------------------------------------------------------ editing (R4, R5, AC-2..AC-4)

    [Fact]
    public void Ac2CheckingOneItemChangesOneCharacter()
    {
        var doc = SpecParser.Parse(Example);
        Assert.True(new SpecEditor(doc).SetChecked(Find(doc, "Production keys"), true));
        var output = SpecSerializer.Serialize(doc);
        Assert.Equal(Example.Length, output.Length);
        Assert.Equal(1, Enumerable.Range(0, Example.Length).Count(i => Example[i] != output[i]));
    }

    [Fact]
    public void Ac3UncheckingAParentUnchecksDescendants()
    {
        var doc = SpecParser.Parse(Example);
        new SpecEditor(doc).SetChecked(Find(doc, "Integrate gateway"), false);
        Assert.Contains("- [ ] Task: Integrate gateway\n  - [ ] Sandbox account\n  - [ ] Production keys\n", SpecSerializer.Serialize(doc));
        Assert.Equal((0, 5), doc.Progress());
    }

    [Fact]
    public void CheckingAHeadingChecksItsOwnBoxAndDescendants()
    {
        var doc = SpecParser.Parse(Example);
        new SpecEditor(doc).SetChecked(Find(doc, "Checkout"), true);
        Assert.Equal((5, 5), doc.Progress());
        Assert.Contains("### [x] Feature: Receipts", SpecSerializer.Serialize(doc));
    }

    [Fact]
    public void CheckingAPlainHeadingAddsItsOwnCheckbox()
    {
        var doc = SpecParser.Parse("## Overview\nText\n### Epic: Empty\n");
        Assert.True(new SpecEditor(doc).SetChecked(Find(doc, "Overview"), true));
        Assert.Equal("## [x] Overview\nText\n### Epic: Empty\n", SpecSerializer.Serialize(doc));
        ReparsesIdentically(doc);
    }

    [Fact]
    public void UppercaseXIsPreservedWhenUntouchedAndWhenRechecked()
    {
        var doc = SpecParser.Parse("- [X] a\n- [X] b\n");
        var e = new SpecEditor(doc);
        e.SetChecked(Find(doc, "b"), false);
        e.SetChecked(Find(doc, "b"), true);
        Assert.Equal("- [X] a\n- [X] b\n", SpecSerializer.Serialize(doc));
    }

    [Fact]
    public void RenameAndRetype()
    {
        var doc = SpecParser.Parse(Example);
        var e = new SpecEditor(doc);
        e.Rename(Find(doc, "Double charge on retry"), "Double\ncharge ");
        e.SetKind(Find(doc, "Double charge"), SpecItemKind.Task);
        e.SetKind(Find(doc, "Production keys"), SpecItemKind.Bug);
        e.SetKind(Find(doc, "Checkout"), SpecItemKind.Section);
        var output = SpecSerializer.Serialize(doc);
        Assert.Contains("\n- [ ] Double charge\n", output);
        Assert.Contains("  - [ ] Bug: Production keys\n", output);
        Assert.Contains("\n## Checkout\n", output);
        ReparsesIdentically(doc);
    }

    [Fact]
    public void CrlfDocumentsGetCrlfOnRegeneratedLines()
    {
        var doc = SpecParser.Parse("# T\r\n- [ ] a\r\n");
        var e = new SpecEditor(doc);
        e.SetChecked(Find(doc, "a"), true);
        e.AddSibling(Find(doc, "a"), "b", SpecItemKind.Task);
        Assert.Equal("# T\r\n- [x] a\r\n- [ ] b\r\n", SpecSerializer.Serialize(doc));
    }

    [Fact]
    public void AddSiblingAndChildTaskListItems()
    {
        var doc = SpecParser.Parse(Example);
        var e = new SpecEditor(doc);
        e.AddSibling(Find(doc, "Double charge on retry"), "New bug", SpecItemKind.Bug);
        e.AddChild(Find(doc, "Production keys"), "Rotate", SpecItemKind.Subtask, asHeading: false);
        e.AddChild(Find(doc, "Payment"), "Refunds", SpecItemKind.Task, asHeading: false);
        e.AddChild(Find(doc, "Receipts"), "Email receipt", SpecItemKind.Task, asHeading: false);
        Assert.Equal(
            Example
                .Replace("  - [ ] Production keys\n", "  - [ ] Production keys\n    - [ ] Rotate\n")
                .Replace("- [ ] Bug: Double charge on retry\n", "- [ ] Bug: Double charge on retry\n- [ ] Bug: New bug\n- [ ] Refunds\n")
                .Replace("### [ ] Feature: Receipts\n", "### [ ] Feature: Receipts\n- [ ] Email receipt\n"),
            SpecSerializer.Serialize(doc));
        Assert.True(doc.IsModified);
        ReparsesIdentically(doc);
    }

    [Fact]
    public void AddChildUnderHeadingWithParagraphAndSubHeadings()
    {
        var doc = SpecParser.Parse("## Epic: A\nIntro text.\n\n### Feature: B\n- [ ] x\n");
        var e = new SpecEditor(doc);
        e.AddChild(Find(doc, "A"), "direct task", SpecItemKind.Task, asHeading: false);
        e.AddChild(Find(doc, "A"), "C", SpecItemKind.Feature, asHeading: true);
        Assert.Equal(
            "## Epic: A\nIntro text.\n\n- [ ] direct task\n\n### Feature: B\n- [ ] x\n\n### Feature: C\n",
            SpecSerializer.Serialize(doc));
        ReparsesIdentically(doc);
    }

    [Fact]
    public void AddHeadingSiblingAndTopLevelItem()
    {
        var doc = SpecParser.Parse(Example);
        var e = new SpecEditor(doc);
        e.AddSibling(Find(doc, "Payment"), "Shipping", SpecItemKind.Feature);
        e.AddSibling(null, "Appendix", SpecItemKind.Section);
        ReparsesIdentically(doc);
        var output = SpecSerializer.Serialize(doc);
        Assert.Contains("- [ ] Bug: Double charge on retry\n\n### Feature: Shipping\n\n### [ ] Feature: Receipts\n", output);
        Assert.EndsWith("\n# Appendix\n", output);

        var empty = SpecParser.Parse(string.Empty);
        new SpecEditor(empty).AddSibling(null, "first", SpecItemKind.Task);
        Assert.Equal("- [ ] first", SpecSerializer.Serialize(empty));
    }

    [Fact]
    public void CanAddChildAsHeadingOnlyUnderShallowHeadings()
    {
        var doc = SpecParser.Parse("# A\n###### F\n- [ ] t\n");
        Assert.True(SpecEditor.CanAddChildAsHeading(doc.Root));
        Assert.True(SpecEditor.CanAddChildAsHeading(Find(doc, "A")));
        Assert.False(SpecEditor.CanAddChildAsHeading(Find(doc, "F")));
        Assert.False(SpecEditor.CanAddChildAsHeading(Find(doc, "t")));
    }

    [Fact]
    public void DeleteKeepsSeparatingBlankLines()
    {
        var doc = SpecParser.Parse(Example);
        var e = new SpecEditor(doc);
        e.Delete(Find(doc, "Double charge on retry"));
        e.Delete(Find(doc, "Integrate gateway"));
        Assert.Equal(
            "# Product Spec\n\n## Epic: Checkout\nSome description that is preserved.\n\n### Feature: Payment\n\n### [ ] Feature: Receipts\n",
            SpecSerializer.Serialize(doc));
        e.Delete(Find(doc, "Checkout"));
        Assert.Equal("# Product Spec\n\n", SpecSerializer.Serialize(doc));
    }

    [Fact]
    public void MoveTaskListItemsAndHeadings()
    {
        var doc = SpecParser.Parse(Example);
        var e = new SpecEditor(doc);
        Assert.False(e.CanMove(Find(doc, "Integrate gateway"), up: true));
        Assert.True(e.Move(Find(doc, "Double charge on retry"), up: true));
        Assert.Contains(
            "### Feature: Payment\n- [ ] Bug: Double charge on retry\n- [x] Task: Integrate gateway\n  - [x] Sandbox account\n  - [ ] Production keys\n\n### [ ] Feature: Receipts",
            SpecSerializer.Serialize(doc));
        ReparsesIdentically(doc);

        Assert.True(e.Move(Find(doc, "Payment"), up: false));
        Assert.Contains("preserved.\n\n### [ ] Feature: Receipts\n\n### Feature: Payment\n- [ ] Bug", SpecSerializer.Serialize(doc));
        ReparsesIdentically(doc);
        Assert.False(e.CanMove(Find(doc, "Payment"), up: false));
    }

    [Fact]
    public void IndentAndOutdentTaskListItems()
    {
        const string text = "## Plan\n- [ ] A\n  note for A\n- [x] B\n  continued B\n  - [ ] B1\n- [ ] C\n";
        var doc = SpecParser.Parse(text);
        var e = new SpecEditor(doc);
        Assert.False(e.CanIndent(Find(doc, "A")));
        Assert.False(e.CanOutdent(Find(doc, "A")));

        Assert.True(e.Indent(Find(doc, "B")));
        Assert.Equal("## Plan\n- [ ] A\n  note for A\n  - [x] B\n    continued B\n    - [ ] B1\n- [ ] C\n", SpecSerializer.Serialize(doc));
        Assert.Equal(SpecItemKind.Subtask, Find(doc, "B").Kind);
        ReparsesIdentically(doc);

        Assert.True(e.Outdent(Find(doc, "B")));
        Assert.Equal(text, SpecSerializer.Serialize(doc));
        Assert.Equal(SpecItemKind.Task, Find(doc, "B").Kind);
        ReparsesIdentically(doc);
    }

    [Fact]
    public void OutdentGoesAfterTheParentSubtreeAndKeepsExplicitKinds()
    {
        var doc = SpecParser.Parse("- [ ] P\n  - [ ] Bug: X\n  - [ ] Y\n\n- [ ] Q\n");
        Assert.True(new SpecEditor(doc).Outdent(Find(doc, "X")));
        Assert.Equal("- [ ] P\n  - [ ] Y\n- [ ] Bug: X\n\n- [ ] Q\n", SpecSerializer.Serialize(doc));
        Assert.Equal(SpecItemKind.Bug, Find(doc, "X").Kind);
        ReparsesIdentically(doc);
    }

    [Fact]
    public void IndentIsBlockedByParagraphTextAndHeadings()
    {
        var doc = SpecParser.Parse("- [ ] A\n\nParagraph\n\n- [ ] B\n## H\n");
        var e = new SpecEditor(doc);
        Assert.False(e.CanIndent(Find(doc, "B")));
        Assert.False(e.CanIndent(Find(doc, "H")));
    }

    [Fact]
    public void Ac4RandomEditSequencesStayConsistentWithReparse()
    {
        var rnd = new Random(42);
        var kinds = Enum.GetValues<SpecItemKind>();
        for (var run = 0; run < 200; run++)
        {
            var doc = SpecParser.Parse(Example);
            var e = new SpecEditor(doc);
            for (var step = 0; step < 8; step++)
            {
                var items = doc.AllItems().ToList();
                var target = items.Count == 0 ? null : items[rnd.Next(items.Count)];
                switch (rnd.Next(9))
                {
                    case 0 when target is not null: e.SetChecked(target, rnd.Next(2) == 0); break;
                    case 1 when target is not null: e.Rename(target, $"renamed {rnd.Next(100)}"); break;
                    case 2 when target is not null: e.SetKind(target, kinds[rnd.Next(kinds.Length)]); break;
                    case 3: e.AddSibling(target, $"sib {rnd.Next(100)}", SpecItemKind.Task); break;
                    case 4: e.AddChild(target ?? doc.Root, $"child {rnd.Next(100)}", SpecItemKind.Feature, rnd.Next(2) == 0); break;
                    case 5 when target is not null: e.Delete(target); break;
                    case 6 when target is not null: e.Move(target, rnd.Next(2) == 0); break;
                    case 7 when target is not null: e.Indent(target); break;
                    case 8 when target is not null: e.Outdent(target); break;
                }

                ReparsesIdentically(doc);
            }
        }
    }

    // ------------------------------------------------------------------ performance (NFR-3)

    [Fact]
    public void Parses5000LinesQuickly()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < 270; i++)
        {
            sb.Append($"## Epic: E{i}\n\nDescription line\n\n### Feature: F{i}\n");
            for (var j = 0; j < 14; j++)
            {
                sb.Append(j % 3 == 0 ? $"- [ ] Task {j}\n" : $"  - [x] Sub {j}\n");
            }
        }

        var text = sb.ToString();
        Assert.True(text.Split('\n').Length >= 5000);
        var doc = SpecParser.Parse(text); // warm-up
        Assert.Equal(text, SpecSerializer.Serialize(doc));

        // The fastest of five runs, so one pause on a busy CI runner (a single run took 103 ms on
        // Windows) doesn't fail the test; a parser that's really slow is slow every time.
        var best = long.MaxValue;
        for (var run = 0; run < 5; run++)
        {
            var sw = Stopwatch.StartNew();
            SpecParser.Parse(text);
            sw.Stop();
            best = Math.Min(best, sw.ElapsedMilliseconds);
        }

        Assert.True(best < 100, $"took {best} ms at best");
    }

    [Fact]
    public void HeadingTitlesDropTrailingWhitespaceAndStillRoundTrip()
    {
        const string text = "## Epic: Billing \t \n#\t\n### Feature: Pay  \n";
        var doc = SpecParser.Parse(text);
        Assert.Equal(["Billing", "", "Pay"], doc.AllItems().Select(i => i.Title).ToList());
        Assert.Equal(text, SpecSerializer.Serialize(doc));
    }

    // A hostile spec must not freeze the UI: a long whitespace run inside a heading once made its regex quadratic.
    [Fact]
    public void PathologicalLongLinesParseInLinearTime()
    {
        var heading = "# a" + new string(' ', 40_000) + "b";
        var task = "- [ ] " + string.Concat(Enumerable.Repeat("Task: ", 20_000)) + string.Concat(Enumerable.Repeat(" \t", 20_000)) + "x";
        var text = $"{heading}\n{task}\n" + new string(' ', 200_000) + "\n";
        SpecParser.Parse("# warm-up\n- [ ] x\n");
        var sw = Stopwatch.StartNew();
        var doc = SpecParser.Parse(text);
        sw.Stop();
        Assert.Equal(text, SpecSerializer.Serialize(doc));
        Assert.True(sw.ElapsedMilliseconds < 500, $"took {sw.ElapsedMilliseconds} ms");
    }

    // ---------------------------------------------------------------- SF-13 plain list items

    private const string Plan =
        "## Delivery order\n" +
        "\n" +
        "1. **Foundation:**\n" +
        "   - Entities and migration\n" +
        "     wrapped onto a second line\n" +
        "   - Contract changes\n" +
        "2. Bug: Double save\n" +
        "\n" +
        "---\n" +
        "* * *\n" +
        "-\n" +
        "- [ ] T1 Real task\n" +
        "  - Done. A note, not a subtask.\n";

    [Fact]
    public void PlainListItemsAreOpenItemsWithoutABox()
    {
        var doc = SpecParser.Parse(Plan);

        var foundation = Find(doc, "**Foundation:**");
        Assert.Equal((SpecItemKind.Task, false), (foundation.Kind, foundation.Checked));
        Assert.Equal(["Entities and migration", "Contract changes"], foundation.ChildItems.Select(i => i.Title));
        Assert.All(foundation.ChildItems, i => Assert.Equal(SpecItemKind.Subtask, i.Kind));
        Assert.Equal(SpecItemKind.Bug, Find(doc, "Double save").Kind);
        Assert.Empty(Find(doc, "T1 Real task").ChildItems);
        Assert.Equal((0, 5), doc.Progress());
        Assert.Equal(SpecItemStatus.Open, Find(doc, "Delivery order").Status);
        RoundTrip(Plan);
    }

    [Fact]
    public void CheckingAPlainItemWritesABoxAndUncheckingRestoresTheLine()
    {
        var doc = SpecParser.Parse(Plan);
        var editor = new SpecEditor(doc);

        editor.SetChecked(Find(doc, "Contract changes"), true);
        Assert.Equal(Plan.Replace("   - Contract changes", "   - [x] Contract changes"), SpecSerializer.Serialize(doc));
        Assert.Equal(SpecItemStatus.Partial, Find(doc, "**Foundation:**").Status);

        editor.SetChecked(Find(doc, "Contract changes"), false);
        Assert.Equal(Plan, SpecSerializer.Serialize(doc));
    }

    [Fact]
    public void CheckingAPlainParentChecksItsChildrenAndSurvivesAReload()
    {
        var doc = SpecParser.Parse(Plan);
        var editor = new SpecEditor(doc);

        editor.SetChecked(Find(doc, "**Foundation:**"), true);
        editor.SetChecked(Find(doc, "Contract changes"), false);
        var text = SpecSerializer.Serialize(doc);

        Assert.Contains("1. [x] **Foundation:**\n   - [x] Entities and migration\n     wrapped", text);
        Assert.Contains("   - [ ] Contract changes\n", text); // boxed, or the reload would read it as a note
        var reloaded = SpecParser.Parse(text);
        Assert.Equal(
            [true, false],
            Find(reloaded, "**Foundation:**").ChildItems.Select(i => i.Checked == true));
    }
}

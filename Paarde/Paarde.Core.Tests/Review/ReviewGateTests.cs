using Paarde.Core.Review;
using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Review;

// specs/enforced-code-review T1–T4.
public class ReviewGateTests
{
    private static readonly ReviewPolicy Required = new(ReviewMode.Required, 2, 10);
    private static readonly ReviewPolicy SuperStrict = new(ReviewMode.SuperStrict, 2, 10);

    private static readonly SpecDocumentRef[] Spec =
    [
        new("specs/x/requirements.md", SpecPhase.Requirements),
        new("specs/x/design.md", SpecPhase.Design),
        new("specs/x/tasks.md", SpecPhase.Tasks),
    ];

    private static ReviewInput Changed(string path, int lines = 1) =>
        new(path, "old\n", string.Join("\n", Enumerable.Range(0, lines).Select(i => $"new {i}")) + "\n");

    [Fact]
    public void SizeCountsOnlyChangedFilesAndLines()
    {
        var unchanged = new ReviewInput("a.cs", "same\n", "same\n");
        var edited = new ReviewInput("b.cs", "a\nb\nc\n", "a\nB\nc\nd\n");

        var size = ChangeSetSize.Measure([unchanged, edited]);

        Assert.Equal(new ChangeSetSize(1, 3), size);
        Assert.False(unchanged.HasChange);
        Assert.Equal(2, edited.AddedLines);
        Assert.Equal(1, edited.RemovedLines);
    }

    [Theory]
    [InlineData(2, 10, false)]
    [InlineData(3, 10, true)]
    [InlineData(2, 11, true)]
    public void LargeIsStrictlyAboveEitherThreshold(int files, int lines, bool large) =>
        Assert.Equal(large, new ChangeSetSize(files, lines).IsLarge(Required));

    [Fact]
    public void OffPlansNothing()
    {
        var plan = ReviewGate.Plan(ReviewPolicy.Default, [Changed("a.cs")], Spec);

        Assert.Same(ReviewPlan.None, plan);
    }

    [Fact]
    public void RequiredSmallNeedsTicksOnly()
    {
        var plan = ReviewGate.Plan(Required, [Changed("b.cs"), Changed("a.cs"), new ReviewInput("c.cs", "x", "x")], []);

        Assert.Equal(["a.cs", "b.cs"], plan.Items.Select(i => i.FilePath));
        Assert.All(plan.Items, i => Assert.True(i.NeedsCheckbox && !i.NeedsQuestion && !i.Optional));
        Assert.False(plan.IsLarge);
    }

    [Fact]
    public void SuperStrictSmallNeedsTickAndQuestion()
    {
        var plan = ReviewGate.Plan(SuperStrict, [Changed("a.cs")], []);

        var item = Assert.Single(plan.Items);
        Assert.True(item.NeedsCheckbox && item.NeedsQuestion);
    }

    [Fact]
    public void RequiredLargeWithSpecKeepsTicksAndAddsSpecChecks()
    {
        var files = Enumerable.Range(0, 3).Select(i => Changed($"f{i}.cs")).ToList();

        var plan = ReviewGate.Plan(Required, files, Spec);

        Assert.True(plan.IsLarge);
        Assert.Equal(3, plan.Items.Count(i => i.Kind == ReviewItemKind.SpecCheck));
        Assert.All(plan.Items.Where(i => i.Kind == ReviewItemKind.CodeFile), i => Assert.True(i.NeedsCheckbox && !i.Optional));
        Assert.Equal(ReviewItemKind.SpecCheck, plan.Items[0].Kind);
    }

    [Fact]
    public void SuperStrictLargeWithSpecMakesCodeOptional()
    {
        var files = Enumerable.Range(0, 3).Select(i => Changed($"f{i}.cs")).ToList();

        var plan = ReviewGate.Plan(SuperStrict, files, Spec);

        Assert.All(plan.Items.Where(i => i.Kind == ReviewItemKind.CodeFile), i => Assert.True(i.Optional && !i.NeedsQuestion));
        Assert.All(plan.Items.Where(i => i.Kind == ReviewItemKind.SpecCheck), i => Assert.True(i.NeedsQuestion && !i.NeedsCheckbox));
    }

    [Fact]
    public void LargeWithoutSpecUsesNormalRules()
    {
        var files = Enumerable.Range(0, 3).Select(i => Changed($"f{i}.cs")).ToList();

        var plan = ReviewGate.Plan(SuperStrict, files, []);

        Assert.True(plan.LargeWithoutSpec);
        Assert.All(plan.Items, i => Assert.True(i.NeedsCheckbox && i.NeedsQuestion && !i.Optional));
    }

    [Fact]
    public void SpecDocumentInChangeAlwaysNeedsBothAndReplacesItsSpecCheck()
    {
        var files = new[] { Changed("specs/x/design.md"), Changed("a.cs"), Changed("b.cs") };

        var plan = ReviewGate.Plan(Required, files, Spec);

        var doc = Assert.Single(plan.Items, i => i.Kind == ReviewItemKind.SpecFileInChange);
        Assert.True(doc.NeedsCheckbox && doc.NeedsQuestion);
        Assert.Equal(SpecPhase.Design, doc.Phase);
        Assert.DoesNotContain(plan.Items, i => i.Kind == ReviewItemKind.SpecCheck && i.FilePath == "specs/x/design.md");
        Assert.Equal(2, plan.Items.Count(i => i.Kind == ReviewItemKind.SpecCheck));
    }

    [Theory]
    [InlineData("specs/a/requirements.md", SpecPhase.Requirements)]
    [InlineData(".kiro/specs/a/Design.md", SpecPhase.Design)]
    [InlineData("sub\\specs\\a\\tasks.md", SpecPhase.Tasks)]
    [InlineData("specs/tasks.md", null)]
    [InlineData("docs/a/design.md", null)]
    public void RecognizesSpecDocuments(string path, SpecPhase? phase) =>
        Assert.Equal(phase, ReviewGate.SpecPhaseOf(path));

    [Fact]
    public void EvaluateCountsWhatRemains()
    {
        var tick = new ReviewItemPlan(ReviewItemKind.CodeFile, "a.cs", true, false, false);
        var both = new ReviewItemPlan(ReviewItemKind.CodeFile, "b.cs", true, true, false);
        var check = new ReviewItemPlan(ReviewItemKind.SpecCheck, "specs/x/design.md", false, true, false, SpecPhase.Design);
        var optional = new ReviewItemPlan(ReviewItemKind.CodeFile, "c.cs", true, false, true);

        var closed = ReviewGate.Evaluate([(tick, ReviewItemProgress.None), (both, new(true, false, "h")), (check, ReviewItemProgress.None), (optional, ReviewItemProgress.None)]);
        var open = ReviewGate.Evaluate([(tick, new(true, false, "h")), (both, new(true, true, "h")), (check, new(false, true, "h")), (optional, ReviewItemProgress.None)]);

        Assert.Equal(new ReviewGateResult(false, 2, 1), closed);
        Assert.True(open.IsOpen);
    }

    [Fact]
    public void CanTickOnlyAfterTheQuestion()
    {
        var both = new ReviewItemPlan(ReviewItemKind.CodeFile, "b.cs", true, true, false);
        var check = new ReviewItemPlan(ReviewItemKind.SpecCheck, "d.md", false, true, false);

        Assert.False(ReviewGate.CanTick(both, ReviewItemProgress.None));
        Assert.True(ReviewGate.CanTick(both, new(false, true, "h")));
        Assert.False(ReviewGate.CanTick(check, new(false, true, "h")));
    }

    [Fact]
    public void CanApplyFileNeedsThatFileAndEverySpecCheck()
    {
        var a = new ReviewItemPlan(ReviewItemKind.CodeFile, "a.cs", true, false, false);
        var b = new ReviewItemPlan(ReviewItemKind.CodeFile, "b.cs", true, false, false);
        var check = new ReviewItemPlan(ReviewItemKind.SpecCheck, "d.md", false, true, false);
        var done = new ReviewItemProgress(true, true, "h");

        Assert.True(ReviewGate.CanApplyFile("./a.cs", [(a, done), (b, ReviewItemProgress.None)]));
        Assert.False(ReviewGate.CanApplyFile("b.cs", [(a, done), (b, ReviewItemProgress.None)]));
        Assert.False(ReviewGate.CanApplyFile("a.cs", [(a, done), (check, ReviewItemProgress.None)]));
    }

    [Fact]
    public void ReconcileClearsProgressWhenContentChanges()
    {
        var reviewed = new ReviewItemProgress(true, true, "h1");

        Assert.Equal(reviewed, ReviewGate.Reconcile(reviewed, "h1"));
        Assert.Equal(new ReviewItemProgress(false, false, "h2", true), ReviewGate.Reconcile(reviewed, "h2"));
        Assert.Equal(new ReviewItemProgress(false, false, "h2", false), ReviewGate.Reconcile(new(false, false, "h1"), "h2"));
        Assert.Equal("h1", ReviewGate.Reconcile(ReviewItemProgress.None, "h1").ContentHash);
    }

    [Fact]
    public void LineEndingOnlyChangeKeepsTheSameHash() =>
        Assert.Equal(new ReviewInput("a", "", "x\ny\n").ContentHash, new ReviewInput("a", "", "x\r\ny\r\n").ContentHash);
}

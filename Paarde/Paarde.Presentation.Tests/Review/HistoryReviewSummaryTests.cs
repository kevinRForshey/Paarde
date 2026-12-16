using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.Review;

public class HistoryReviewSummaryTests
{
    private static RunSession Session(ReviewRecord? review) =>
        new("id", DateTimeOffset.UnixEpoch, "/repo", "p", "raw", "t", [], [], "Do it", RunKind.Build, review);

    [Fact]
    public void ReviewedRun_ShowsTheSummary()
    {
        var record = new ReviewRecord(ReviewMode.Required, false, false, [new ReviewRecordFile("a.cs", ReviewItemKind.CodeFile, true, false, 0, 0, null)]);

        var row = HistorySessionRow.From(Session(record));

        Assert.EndsWith(" · " + record.Summary(), row.DisplayText);
    }

    [Fact]
    public void UnreviewedRun_HasNoSummary()
    {
        Assert.DoesNotContain("Reviewed", HistorySessionRow.From(Session(null)).DisplayText);
    }
}

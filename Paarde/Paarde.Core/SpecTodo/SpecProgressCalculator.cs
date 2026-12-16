namespace Paarde.Core.SpecTodo;

// specs/spec-working-set R3.5: done / total counts for one spec file. Total counts every item with its own
// checkbox (task-list lines and checkbox headings); Done counts the checked ones.
public readonly record struct SpecProgress(int Done, int Total)
{
    public static SpecProgress Empty { get; } = new(0, 0);

    // Whole-number percentage, 0 when there's nothing to count.
    public int Percent => Total == 0 ? 0 : (int)Math.Round(Done * 100.0 / Total);

    public bool IsComplete => Total > 0 && Done == Total;
}

// The single counting rule shared by the ToDo header and the Specs page working list. Pure: no I/O.
public static class SpecProgressCalculator
{
    public static SpecProgress Calculate(string? text) =>
        string.IsNullOrEmpty(text) ? SpecProgress.Empty : Calculate(SpecParser.Parse(text));

    public static SpecProgress Calculate(SpecDocument? document)
    {
        if (document is null)
        {
            return SpecProgress.Empty;
        }

        var done = 0;
        var total = 0;
        foreach (var item in document.AllItems())
        {
            if (!item.HasOwnCheckbox)
            {
                continue;
            }

            total++;
            if (item.Checked == true)
            {
                done++;
            }
        }

        return new SpecProgress(done, total);
    }
}

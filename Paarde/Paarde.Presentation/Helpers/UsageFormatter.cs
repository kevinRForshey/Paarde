using System.Globalization;

namespace Paarde.Presentation.Helpers;

// specs/ease-of-use R6.2, R6.4: "$0.04 · 12.3k in / 1.1k out · 38 s". Each part only when the
// runner reported it, so a runner without cost never shows "$0.00".
public static class UsageFormatter
{
    private const string Separator = " · ";

    public static string Format(double? costUsd, long? inputTokens, long? outputTokens, long? durationMs)
    {
        var parts = new List<string>(3);
        if (costUsd is { } cost)
        {
            parts.Add(Cost(cost));
        }

        if (inputTokens is not null || outputTokens is not null)
        {
            parts.Add($"{Tokens(inputTokens ?? 0)} in / {Tokens(outputTokens ?? 0)} out");
        }

        if (durationMs is { } ms)
        {
            parts.Add(Duration(TimeSpan.FromMilliseconds(ms)));
        }

        return string.Join(Separator, parts);
    }

    // Under a cent reads "<$0.01", never "$0.00" (R6.4).
    public static string Cost(double usd) => usd switch
    {
        <= 0 => "$0",
        < 0.01 => "<$0.01",
        _ => "$" + usd.ToString("0.00", CultureInfo.InvariantCulture),
    };

    public static string Tokens(long count) => count switch
    {
        < 1_000 => count.ToString(CultureInfo.InvariantCulture),
        < 1_000_000 => (count / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k",
        _ => (count / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M",
    };

    public static string Duration(TimeSpan duration) => duration.TotalSeconds < 60
        ? $"{Math.Max(0, (int)Math.Round(duration.TotalSeconds))} s"
        : $"{(int)duration.TotalMinutes} min {duration.Seconds} s";
}

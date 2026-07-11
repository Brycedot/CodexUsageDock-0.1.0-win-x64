namespace CodexUsageDock.Models;

public sealed record RateLimitWindow(
    string Label,
    double UsedPercent,
    int? WindowDurationMins,
    DateTimeOffset? ResetsAt)
{
    public double RemainingPercent => Math.Clamp(100d - UsedPercent, 0d, 100d);
}

public sealed record DailyUsageBucket(DateOnly Date, long Tokens);

public sealed record UsageSummary(
    long? LifetimeTokens,
    long? PeakDailyTokens,
    long? LongestRunningTurnSec,
    int? CurrentStreakDays,
    int? LongestStreakDays);

public sealed record UsageSnapshot(
    string PlanType,
    RateLimitWindow? Primary,
    RateLimitWindow? Secondary,
    UsageSummary? Summary,
    IReadOnlyList<DailyUsageBucket> DailyUsage,
    DateTimeOffset UpdatedAt,
    string Source,
    string? Error = null,
    bool IsDemo = false)
{
    public double MostConstrainedRemaining
    {
        get
        {
            var values = new[] { Primary?.RemainingPercent, Secondary?.RemainingPercent }
                .Where(value => value.HasValue)
                .Select(value => value!.Value)
                .ToArray();
            return values.Length == 0 ? 0d : values.Min();
        }
    }

    public double HighestUsedPercent => 100d - MostConstrainedRemaining;
}


using CodexUsageDock.Models;

namespace CodexUsageDock.Services;

public static class DemoUsageFactory
{
    public static UsageSnapshot Create()
    {
        var now = DateTimeOffset.Now;
        var buckets = new long[] { 18_400, 31_200, 25_800, 46_600, 39_900, 68_300, 42_700 }
            .Select((tokens, index) => new DailyUsageBucket(DateOnly.FromDateTime(DateTime.Today.AddDays(index - 6)), tokens))
            .ToArray();

        return new UsageSnapshot(
            "Pro",
            new RateLimitWindow("5 小时额度", 22d, 300, now.AddHours(3).AddMinutes(12)),
            new RateLimitWindow("每周额度", 3d, 10_080, now.AddDays(5).AddHours(9)),
            new UsageSummary(1_283_420, 68_300, 1_042, 6, 19),
            buckets,
            now,
            "演示数据",
            IsDemo: true);
    }
}


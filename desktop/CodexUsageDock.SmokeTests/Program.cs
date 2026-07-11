using System.Text.Json;
using CodexUsageDock.Services;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

Assert(UsageColorScale.GetLevel(0) == UsageLevel.Safe, "0% 应为绿色");
Assert(UsageColorScale.GetLevel(59.999) == UsageLevel.Safe, "59.999% 应为绿色");
Assert(UsageColorScale.GetLevel(60) == UsageLevel.Warning, "60% 应为橙色");
Assert(UsageColorScale.GetLevel(84.999) == UsageLevel.Warning, "84.999% 应为橙色");
Assert(UsageColorScale.GetLevel(85) == UsageLevel.Critical, "85% 应为红色");

using var account = JsonDocument.Parse("""
{
  "id": 1,
  "result": { "account": { "type": "chatgpt", "planType": "pro" } }
}
""");
using var rates = JsonDocument.Parse("""
{
  "id": 2,
  "result": {
    "rateLimits": {
      "primary": { "usedPercent": 22, "windowDurationMins": 300, "resetsAt": 1783664308 },
      "secondary": { "usedPercent": 3, "windowDurationMins": 10080, "resetsAt": 1784251108 }
    }
  }
}
""");
using var usage = JsonDocument.Parse("""
{
  "id": 3,
  "result": {
    "summary": { "lifetimeTokens": 1234567, "peakDailyTokens": 45678, "currentStreakDays": 8 },
    "dailyUsageBuckets": [{ "startDate": "2026-07-09", "tokens": 12345 }]
  }
}
""");

var snapshot = CodexAppServerClient.ParseSnapshot(account.RootElement, rates.RootElement, usage.RootElement);
Assert(snapshot.PlanType == "Pro", "套餐名称解析失败");
Assert(snapshot.Primary?.RemainingPercent == 78, "5 小时剩余百分比解析失败");
Assert(snapshot.Secondary?.RemainingPercent == 97, "每周剩余百分比解析失败");
Assert(snapshot.DailyUsage.Count == 1, "每日 Token 桶解析失败");

Console.WriteLine("CodexUsageDock smoke tests passed.");


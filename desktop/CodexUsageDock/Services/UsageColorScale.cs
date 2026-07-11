using System.Windows.Media;

namespace CodexUsageDock.Services;

public enum UsageLevel
{
    Safe,
    Warning,
    Critical
}

public static class UsageColorScale
{
    public const double WarningThreshold = 60d;
    public const double CriticalThreshold = 85d;

    public static readonly Color Green = Color.FromRgb(0x36, 0xD3, 0x99);
    public static readonly Color Orange = Color.FromRgb(0xF5, 0x9E, 0x0B);
    public static readonly Color Red = Color.FromRgb(0xFB, 0x5A, 0x68);

    public static UsageLevel GetLevel(double usedPercent) => usedPercent switch
    {
        < WarningThreshold => UsageLevel.Safe,
        < CriticalThreshold => UsageLevel.Warning,
        _ => UsageLevel.Critical
    };

    public static Color GetColor(double usedPercent) => GetLevel(usedPercent) switch
    {
        UsageLevel.Safe => Green,
        UsageLevel.Warning => Orange,
        _ => Red
    };

    public static string GetChineseLabel(double usedPercent) => GetLevel(usedPercent) switch
    {
        UsageLevel.Safe => "额度充足",
        UsageLevel.Warning => "需要关注",
        _ => "即将耗尽"
    };
}


using System.Globalization;
using System.IO;
using System.Windows;

namespace CodexUsageDock.Services;

public enum AppLanguage
{
    Chinese,
    English
}

public static class LocalizationService
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexUsageDock",
        "language.txt");

    private static readonly IReadOnlyDictionary<string, (string Chinese, string English)> Texts =
        new Dictionary<string, (string, string)>
        {
            ["L.PlanConnecting"] = ("连接中", "CONNECTING"),
            ["L.ReadingQuota"] = ("正在读取官方额度", "Reading official quota"),
            ["L.CompactTip"] = ("收起为悬浮小组件", "Collapse to floating widget"),
            ["L.CloseTip"] = ("关闭用量监控", "Close usage monitor"),
            ["L.CurrentAvailable"] = ("当前可用额度", "CURRENT AVAILABILITY"),
            ["L.QuotaSufficient"] = ("额度充足", "AVAILABLE"),
            ["L.RemainingTightest"] = ("剩余 · 取最紧张的额度窗口", "Remaining · most constrained window"),
            ["L.Pace"] = ("消耗速度", "PACE"),
            ["L.EstablishingBaseline"] = ("建立基线中", "Building baseline"),
            ["L.Source"] = ("数据来源", "SOURCE"),
            ["L.ConnectionFailed"] = ("连接失败", "CONNECTION FAILED"),
            ["L.FiveHour"] = ("5 小时额度", "5-HOUR LIMIT"),
            ["L.Weekly"] = ("每周额度", "WEEKLY LIMIT"),
            ["L.ReadingReset"] = ("读取重置时间…", "Reading reset time…"),
            ["L.TasksActivity"] = ("任务与 Token 活动", "TASKS & TOKEN ACTIVITY"),
            ["L.CodexTasks"] = ("Codex 任务", "CODEX TASKS"),
            ["L.AutoSync"] = ("自动同步", "Auto sync"),
            ["L.NoTasks"] = ("当前没有正在运行或刚完成的任务", "No running or recently completed tasks"),
            ["L.TaskTip"] = ("双击进入任务；右键可从详情页隐藏", "Double-click to open; right-click to hide"),
            ["L.HideTask"] = ("不再在详情页显示", "Hide from details"),
            ["L.PeakDay"] = ("峰值单日", "PEAK DAY"),
            ["L.CurrentStreak"] = ("当前连续", "CURRENT STREAK"),
            ["L.LongestTask"] = ("最长任务", "LONGEST TASK"),
            ["L.NotRefreshed"] = ("尚未刷新", "Not refreshed"),
            ["L.OpenUsage"] = ("打开官方用量页", "Open official usage"),
            ["L.OpenUsageTip"] = ("在浏览器中打开 OpenAI 官方 Codex 用量页面", "Open the official Codex usage page"),
            ["L.PinTip"] = ("切换始终置顶", "Toggle always on top"),
            ["L.DockTip"] = ("贴靠当前屏幕右侧", "Dock to the right"),
            ["L.Refresh"] = ("立即刷新", "Refresh"),
            ["L.Refreshing"] = ("刷新中…", "Refreshing…"),
            ["L.RefreshTip"] = ("立即从官方 app-server 重新读取用量", "Refresh from the official app-server"),
            ["L.Exit"] = ("退出流量监控", "Exit usage monitor"),
            ["L.OpenDetails"] = ("打开详情页", "Open details"),
            ["L.Language"] = ("切换语言", "Language"),
            ["L.Chinese"] = ("中文", "Chinese"),
            ["L.English"] = ("英文", "English"),
            ["L.WaitingActivity"] = ("等待官方活动数据", "Waiting for activity data")
        };

    public static AppLanguage Current { get; private set; } = AppLanguage.Chinese;
    public static bool IsEnglish => Current == AppLanguage.English;

    public static void Initialize(ResourceDictionary resources)
    {
        try
        {
            var saved = File.Exists(PreferencePath) ? File.ReadAllText(PreferencePath).Trim() : string.Empty;
            Current = saved.Equals("en", StringComparison.OrdinalIgnoreCase)
                ? AppLanguage.English
                : AppLanguage.Chinese;
        }
        catch
        {
            Current = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase)
                ? AppLanguage.English
                : AppLanguage.Chinese;
        }
        ApplyResources(resources);
    }

    public static void SetLanguage(AppLanguage language)
    {
        Current = language;
        ApplyResources(Application.Current.Resources);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
            File.WriteAllText(PreferencePath, language == AppLanguage.English ? "en" : "zh");
        }
        catch
        {
            // A read-only profile should not prevent the in-memory language switch.
        }
    }

    public static string T(string key) => Texts.TryGetValue(key, out var value)
        ? IsEnglish ? value.English : value.Chinese
        : key;

    private static void ApplyResources(ResourceDictionary resources)
    {
        foreach (var (key, value) in Texts)
            resources[key] = IsEnglish ? value.English : value.Chinese;
    }
}

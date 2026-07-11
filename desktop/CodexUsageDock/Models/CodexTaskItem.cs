namespace CodexUsageDock.Models;

public sealed record CodexTaskItem(
    string ThreadId,
    string Title,
    bool IsRunning,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset UpdatedAt,
    long? TotalTokens)
{
    public bool IsCompleted => !IsRunning;
    public string StatusGlyph => IsRunning ? "●" : "✓";
    public string StatusText => IsRunning ? "运行中" : "已完成";

    public string WorkTimeText
    {
        get
        {
            var end = IsRunning ? DateTimeOffset.Now : CompletedAt ?? UpdatedAt;
            var elapsed = end - StartedAt;
            if (elapsed < TimeSpan.Zero)
                elapsed = TimeSpan.Zero;
            return elapsed.TotalHours >= 1
                ? $"{(int)elapsed.TotalHours}h {elapsed.Minutes:00}m"
                : elapsed.TotalMinutes >= 1
                    ? $"{(int)elapsed.TotalMinutes}m {elapsed.Seconds:00}s"
                    : $"{Math.Max(0, elapsed.Seconds)}s";
        }
    }

    public string TokenText => TotalTokens switch
    {
        >= 1_000_000 => $"{TotalTokens.Value / 1_000_000d:0.0}M tokens",
        >= 1_000 => $"{TotalTokens.Value / 1_000d:0.0}K tokens",
        >= 0 => $"{TotalTokens.Value:N0} tokens",
        _ => "Token 读取中"
    };
}

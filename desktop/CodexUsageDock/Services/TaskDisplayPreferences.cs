using System.IO;
using System.Text.Json;

namespace CodexUsageDock.Services;

public sealed class TaskDisplayPreferences
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly HashSet<string> _hiddenThreadIds;

    public TaskDisplayPreferences()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexUsageDock");
        _path = Path.Combine(directory, "task-display.json");
        _hiddenThreadIds = Load(_path);
    }

    public bool IsHidden(string threadId)
    {
        lock (_gate)
            return _hiddenThreadIds.Contains(threadId);
    }

    public void Hide(string threadId)
    {
        lock (_gate)
        {
            if (!_hiddenThreadIds.Add(threadId))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(
                new PreferenceData(2, _hiddenThreadIds.OrderBy(id => id).ToArray()),
                new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static HashSet<string> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var data = JsonSerializer.Deserialize<PreferenceData>(File.ReadAllText(path));
            // Version 1 mixed right-click hides with the old double-click dismissal behavior.
            // Reset it once so a resumed task cannot remain invisibly hidden forever.
            if (data?.Version != 2)
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return new HashSet<string>(data?.HiddenThreadIds ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed record PreferenceData(int Version, string[] HiddenThreadIds);
}

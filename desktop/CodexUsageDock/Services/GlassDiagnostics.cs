using System.Diagnostics;
using System.IO;

namespace CodexUsageDock.Services;

internal enum CompactGlassDebugMode
{
    BackdropOnly,
    BackdropPlusTint,
    BackdropPlusTintAndEdges,
    FullGlass
}

internal static class GlassDiagnostics
{
#if DEBUG
    private static readonly object FileLock = new();
    public static bool EnableGlassDiagnostics { get; set; } =
        Environment.GetEnvironmentVariable("CODEX_USAGE_GLASS_DIAGNOSTICS") == "1";

    public static string LogPath { get; } = Path.Combine(Path.GetTempPath(), "CodexUsageDock-glass-diagnostics.log");

    public static void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [Glass] {message}";
        Debug.WriteLine(line);
        if (!EnableGlassDiagnostics)
            return;

        lock (FileLock)
            File.AppendAllText(LogPath, line + Environment.NewLine);
    }
#else
    public static bool EnableGlassDiagnostics
    {
        get => false;
        set { }
    }

    public static void Log(string message) { }
#endif
}
